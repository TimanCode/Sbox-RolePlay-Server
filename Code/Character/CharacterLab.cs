using System;
using Roleplay.Administration;
using Roleplay.Persistence;

namespace Roleplay;

public sealed partial class CharacterLab : Component, Component.INetworkListener, IChatEvent
{
	[ConVar( "rp_test_guests", ConVarFlags.Server )]
	public static bool TestGuests { get; set; }

	internal static bool Authority => Networking.IsHost && (Application.IsDedicatedServer || Game.IsEditor);

	enum Phase { Connected, Authenticated, AccountLoaded, CharacterSelection, SpawnSelection, Loading, Playing, Disconnecting }

	sealed class Session
	{
		public Phase State;
		public long Account;
		public Guid Character;
		public Guid Token = Guid.NewGuid();
		public double NextIntent;
		public double NextMutation;
		public double NextPersonnel, ConfirmUntil;
		public double NextInventory;
		public double NextNearby;
		public Guid[] NearbyIds = [];
		public Units.Command PendingPersonnel, Confirmed;
		public Units.ServiceRecord PreviewRecord;
		public float Deadline = Time.Now + 60;
		public CharacterMovement Pawn;
		public bool Guest;
		public GameObject VoiceObject;
		public bool Muted;
		public double NextVoiceCheck;
		public readonly ChatLimit ChatLimit = new();
		public double NextSave;
	}

	readonly Dictionary<Connection, Session> sessions = new();
	CharacterRegistry registry;
	readonly Dictionary<Guid, Vector3> lastPositions = new();
	readonly Dictionary<Guid, LabSave> savedStats = new();
	readonly StatUpdateScheduler updates = new();

	protected override void OnFixedUpdate()
	{
		if ( !Authority ) return;
		if ( Application.IsDedicatedServer && LocalDatabase.Failed )
		{
			foreach ( var peer in sessions.Keys.ToArray() )
				if ( peer.IsActive ) peer.Kick( "Storage unavailable. Maintenance in progress." );
			return;
		}
		updates.Tick( RealTime.NowDouble, 8 );
		foreach ( var pair in sessions )
		{
			var session = pair.Value;
			if ( Application.IsDedicatedServer && session.State == Phase.Playing && RealTime.NowDouble >= session.NextVoiceCheck )
				UpdateVoice( pair.Key, session );
			if ( session.State == Phase.Playing && !session.Guest && Application.IsDedicatedServer &&
				RealTime.NowDouble >= session.NextSave && session.Pawn.IsValid() )
			{
				Save( session );
				break;
			}
			if ( pair.Value.State != Phase.Connected || Time.Now < pair.Value.Deadline ) continue;
			pair.Value.State = Phase.Disconnecting;
			pair.Key.Kick( "Lab connection timeout" );
			break;
		}
	}

	protected override void OnStart()
	{
		if ( Application.IsDedicatedServer && !Networking.IsActive && !Networking.IsConnecting )
		{
			Networking.CreateLobby( new Sandbox.Network.LobbyConfig
			{
				MaxPlayers = 64,
				Hidden = true,
				DestroyWhenHostLeaves = true
			} );
		}
		if ( !Application.IsDedicatedServer ) OpenTerminal();
		if ( !Authority ) return;
		if ( Application.IsDedicatedServer )
		{
			LocalDatabase.Begin();
			CharacterFiles.Reset();
		}
		try
		{
			if ( Application.IsDedicatedServer ) CharacterFiles.Import();
			registry = LoadRegistry();
		}
		catch ( Exception error ) { Log.Error( error ); }
		DedicatedAdministration.Start( number => registry?.Find( number )?.Account ?? 0,
			account => sessions.Values.FirstOrDefault( s => s.Account == account && Current( s ) )?.Pawn.CharacterNumber
				?? registry?.Cards( account ).OrderBy( c => c.Slot ).FirstOrDefault()?.Number );
		InitializeUnits();
		if ( Application.IsDedicatedServer )
		{
			if ( StorageReady ) Log.Info( "RP PostgreSQL ready" );
			else Log.Error( "RP storage maintenance. Player login disabled." );
		}
		LaatSpace.Deploy( this );
		foreach ( var peer in Connection.All )
		{
			Connect( peer );
			if ( peer.IsActive ) Activate( peer );
		}
		if ( Game.IsEditor && Connection.Local is { } local )
		{
			Connect( local );
			Activate( local );
		}
	}

	void Component.INetworkListener.OnConnected( Connection peer ) => Connect( peer );
	void Component.INetworkListener.OnActive( Connection peer ) => Activate( peer );

	static void UpdateVoice( Connection peer, Session session )
	{
		session.NextVoiceCheck = RealTime.NowDouble + 0.25;
		bool muted = DedicatedAdministration.Restriction( peer, "mute" ) != null;
		if ( session.VoiceObject.IsValid() && session.Muted == muted ) return;

		// Voice follows network ownership. Keep the character itself under dedicated authority.
		var channel = new GameObject( false, "Player voice" );
		var voice = channel.Components.Create<Voice>();
		voice.WorldspacePlayback = false;
		voice.PushToTalkInput = "Voice";
		voice.Enabled = !muted;
		channel.Enabled = true;
		if ( !channel.NetworkSpawn( new NetworkSpawnOptions
			{ Owner = muted ? null : peer, OwnerTransfer = OwnerTransfer.Fixed, OrphanedMode = NetworkOrphaned.Destroy } ) )
		{
			channel.Destroy();
			if ( muted && session.VoiceObject.IsValid() ) session.VoiceObject.Destroy();
			return;
		}
		if ( session.VoiceObject.IsValid() ) session.VoiceObject.Destroy();
		session.VoiceObject = channel;
		session.Muted = muted;
	}

	void IChatEvent.OnChatMessage( ChatMessageEvent e )
	{
		e.Suppress = true;
	}

	void Connect( Connection peer )
	{
		if ( !Authority || peer.IsDedicatedServer || sessions.ContainsKey( peer ) ) return;
		if ( peer != Connection.Local )
		{
			peer.CanSpawnObjects = false;
			peer.CanRefreshObjects = false;
			peer.CanDestroyObjects = false;
		}
		sessions.Add( peer, new Session() );
	}

	void Activate( Connection peer )
	{
		if ( !Authority || !sessions.TryGetValue( peer, out var session ) || session.State != Phase.Connected ) return;
		if ( Application.IsDedicatedServer && !StorageReady )
		{
			session.State = Phase.Disconnecting;
			peer.Kick( "Server storage maintenance" );
			return;
		}
		var duplicate = sessions.Values.Any( s => s != session && s.State != Phase.Connected && !s.Guest && s.Account == (long)peer.SteamId );
		session.Guest = duplicate && Application.IsDedicatedServer && TestGuests;
		if ( ((!peer.IsActive || peer.SteamId == 0) && !(Game.IsEditor && peer == Connection.Local)) ||
			(duplicate && !session.Guest) || (Application.IsDedicatedServer && !Networking.IsActive) )
		{
			session.State = Phase.Disconnecting;
			peer.Kick( "Invalid or duplicate lab session" );
			return;
		}

		if ( DedicatedAdministration.Restriction( peer, "ban" ) is { } ban )
		{
			session.State = Phase.Disconnecting;
			peer.Kick( $"Бан до {ban.Until:dd.MM.yyyy HH:mm} UTC · {ban.Reason}" );
			return;
		}
		session.State = Phase.Authenticated;
		session.Account = session.Guest ? 0L : (long)peer.SteamId;
		if ( session.Guest )
		{
			session.Character = Guid.NewGuid();
			Spawn( peer, session, false );
			return;
		}
		if ( Game.IsEditor && session.Account == 0 ) session.Account = 1;
		try
		{
			if ( registry == null ) throw new InvalidOperationException();
			if ( Application.IsDedicatedServer && !registry.Known( session.Account ) &&
				CharacterFiles.Load( session.Account ) is { } old )
			{
				if ( registry.Contains( old.Id ) ) throw new InvalidOperationException( "Duplicate character id" );
				CharacterFiles.Store( session.Account, old.Id, old.Save, old.Position );
				if ( registry.Create( session.Account, 1, "Clone", old.Id ) is { } error ) throw new InvalidOperationException( error );
			}
			session.State = Phase.AccountLoaded;
			session.State = Phase.CharacterSelection;
		}
		catch ( Exception error ) { StorageFailure( peer, session, error ); }
	}

	void Spawn( Connection peer, Session session, bool restart )
	{
		session.State = Phase.SpawnSelection;
		for ( int i = -1; i < 100; i++ )
		{
			var point = WorldPosition + new Vector3( i % 10 - 4, i / 10 - 4, 0 ) * 56;
			if ( i < 0 && !lastPositions.TryGetValue( session.Character, out point ) ) continue;
			var floor = Scene.Trace.Ray( point + Vector3.Up * 80, point - Vector3.Up * 32 ).Run();
			if ( !floor.Hit || floor.Normal.z < 0.8f ) continue;
			var spawn = floor.EndPosition + Vector3.Up * 2;
			if ( Scene.Trace.Sphere( 16, spawn + Vector3.Up * 16, spawn + Vector3.Up * 56 ).Run().Hit ||
				sessions.Values.Any( s => s.Pawn.IsValid() && s.Pawn.WorldPosition.Distance( spawn ) < 40 ) ) continue;

			session.State = Phase.Loading;
			var root = new GameObject( false, "Lab Human" );
			root.Tags.Add( "rp-character" );
			root.WorldPosition = spawn;
			var motor = root.Components.Create<CharacterController>();
			motor.Radius = 16;
			motor.Height = 72;
			var stats = root.Components.Create<CharacterStats>();
			try
			{
				stats.Bind( session.Character, peer, updates, savedStats.GetValueOrDefault( session.Character ), restart );
			}
			catch ( Exception error )
			{
				Log.Error( error );
				root.Destroy();
				break;
			}
			session.Pawn = root.Components.Create<CharacterMovement>();
			session.Pawn.CharacterId = session.Character;
			if ( !session.Guest )
			{
				var card = registry.Active( session.Character ).Card;
				session.Pawn.CharacterNumber = card.Number;
				session.Pawn.Callsign = card.Callsign;
			}
			BindService( session );
			BindInventory( session );
			session.Pawn.Bind( peer, stats.Simulation, motor );
			root.Components.Create<CharacterCamera>();
			root.Components.Create<CloneWardrobe>();
			root.Components.Create<CharacterPresentation>();
			var admin = Application.IsDedicatedServer && !session.Guest ? root.Components.Create<AdminEndpoint>() : null;
			root.Enabled = true;
			if ( Networking.IsActive && !root.NetworkSpawn( new NetworkSpawnOptions
				{ Owner = null, OwnerTransfer = OwnerTransfer.Fixed, OrphanedMode = NetworkOrphaned.Destroy } ) )
			{
				root.Destroy();
				break;
			}
			session.State = Phase.Playing;
			if ( Application.IsDedicatedServer ) UpdateVoice( peer, session );
			if ( admin != null ) DedicatedAdministration.Join( peer, admin );
			Log.Info( $"Character active: {peer.Id}, playing: {sessions.Values.Count( s => s.State == Phase.Playing )}" );
			return;
		}
		session.State = Phase.Disconnecting;
		peer.Kick( "Lab spawn failed" );
	}

	internal bool Respawn( CharacterMovement pawn, Physiology simulation, Guid death, Guid request )
	{
		if ( !Authority || !sessions.Values.Any( s => s.Pawn == pawn && Current( s ) ) ) return false;
		var old = pawn.WorldPosition;
		try
		{
			return simulation.Respawn( death, request, () =>
			{
				for ( int i = 0; i < 100; i++ )
				{
					var point = WorldPosition + new Vector3( i % 10 - 4, i / 10 - 4, 0 ) * 56;
					var floor = Scene.Trace.Ray( point + Vector3.Up * 80, point - Vector3.Up * 32 ).IgnoreGameObjectHierarchy( pawn.GameObject ).Run();
					if ( !floor.Hit || floor.Normal.z < 0.8f ) continue;
					var spawn = floor.EndPosition + Vector3.Up * 2;
					if ( Scene.Trace.Sphere( 16, spawn + Vector3.Up * 16, spawn + Vector3.Up * 56 )
						.IgnoreGameObjectHierarchy( pawn.GameObject ).Run().Hit ||
						sessions.Values.Any( s => s.Pawn != pawn && s.Pawn.IsValid() && s.Pawn.WorldPosition.Distance( spawn ) < 40 ) ) continue;
					pawn.WorldPosition = spawn;
					return true;
				}
				return false;
			} );
		}
		finally
		{
			if ( !simulation.Body.Alive ) pawn.WorldPosition = old;
		}
	}

	bool StorageReady => registry != null && units != null && DedicatedAdministration.Ready && !LocalDatabase.Failed;

	bool Save( Session session )
	{
		if ( session.Guest || !Current( session ) ) return false;
		session.NextSave = RealTime.NowDouble + 30;
		try
		{
			var snapshot = session.Pawn.GetComponent<CharacterStats>().SaveLab();
			savedStats[session.Character] = snapshot;
			if ( session.Pawn.Mode == Locomotion.Grounded && session.Pawn.Seat == Occupancy.OnFoot ) lastPositions[session.Character] = session.Pawn.WorldPosition;
			if ( Application.IsDedicatedServer )
				CharacterFiles.Store( session.Account, session.Character, snapshot,
					lastPositions.TryGetValue( session.Character, out var position ) ? position : null );
			return true;
		}
		catch ( Exception error )
		{
			session.NextSave = RealTime.NowDouble + 5;
			Log.Error( $"Save failed for {session.Character}. Check PostgreSQL queue before restart. {error}" );
			return false;
		}
	}

	protected override void OnDestroy()
	{
		if ( chat.IsValid() ) chat.GameObject.Destroy();
		CloseTerminal();
		foreach ( var parcel in parcels.Values )
			if ( parcel.IsValid() ) parcel.Destroy();
		if ( !Application.IsDedicatedServer ) return;
		foreach ( var session in sessions.Values )
			if ( session.Pawn.IsValid() && !session.Guest && Current( session ) && !Save( session ) ) Log.Error( "Shutdown with pending character save" );
		foreach ( var session in sessions.Values )
			if ( session.VoiceObject.IsValid() ) session.VoiceObject.Destroy();
		StopUnits();
		DedicatedAdministration.Stop();
	}

	void Component.INetworkListener.OnDisconnected( Connection peer )
	{
		if ( !Authority || !sessions.Remove( peer, out var session ) ) return;
		DedicatedAdministration.Leave( peer );
		units?.Refresh();
		if ( session.VoiceObject.IsValid() ) session.VoiceObject.Destroy();
		if ( !session.Pawn.IsValid() ) return;
		if ( !session.Guest && Current( session ) && !Save( session ) ) Log.Error( "Disconnected with pending character save" );
		session.State = Phase.Disconnecting;
		session.Pawn.Unbind();
		session.Pawn.GameObject.Destroy();
	}
}
