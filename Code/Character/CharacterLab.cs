using System;

namespace Roleplay;

public sealed class CharacterLab : Component, Component.INetworkListener
{
	internal static bool Authority => Networking.IsHost && (Application.IsDedicatedServer || Game.IsEditor);

	enum Phase { Connected, Authenticated, AccountLoaded, CharacterSelection, SpawnSelection, Loading, Playing, Disconnecting }

	sealed class Session
	{
		public Phase State;
		public long Account;
		public Guid Character;
		public float Deadline = Time.Now + 60;
		public CharacterMovement Pawn;
	}

	readonly Dictionary<Connection, Session> sessions = new();
	readonly Dictionary<long, Guid> characters = new();
	readonly Dictionary<Guid, Vector3> lastPositions = new();
	readonly Dictionary<Guid, LabSave> savedStats = new();
	readonly StatUpdateScheduler updates = new();

	protected override void OnFixedUpdate()
	{
		if ( !Authority ) return;
		updates.Tick( RealTime.NowDouble, 8 );
		foreach ( var pair in sessions )
		{
			if ( pair.Value.State != Phase.Connected || Time.Now < pair.Value.Deadline ) continue;
			pair.Value.State = Phase.Disconnecting;
			pair.Key.Kick( "Lab connection timeout" );
			break;
		}
	}

	protected override void OnStart()
	{
		if ( !Authority ) return;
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
		if ( ((!peer.IsActive || peer.SteamId == 0) && !(Game.IsEditor && peer == Connection.Local)) ||
			sessions.Values.Any( s => s != session && s.State == Phase.Playing && s.Account == peer.SteamId ) )
		{
			session.State = Phase.Disconnecting;
			peer.Kick( "Invalid or duplicate lab session" );
			return;
		}

		// Lab only: one temporary account and one character per authenticated connection.
		session.State = Phase.Authenticated;
		session.Account = peer.SteamId;
		if ( !characters.ContainsKey( session.Account ) ) characters.Add( session.Account, Guid.NewGuid() );
		session.State = Phase.AccountLoaded;
		session.State = Phase.CharacterSelection;
		session.Character = characters[session.Account];
		session.State = Phase.SpawnSelection;
		for ( int i = -1; i < 36; i++ )
		{
			var point = WorldPosition + new Vector3( i % 6 - 2, i / 6 - 2, 0 ) * 56;
			if ( i < 0 && !lastPositions.TryGetValue( session.Character, out point ) ) continue;
			var floor = Scene.Trace.Ray( point + Vector3.Up * 80, point - Vector3.Up * 32 ).Run();
			if ( !floor.Hit || floor.Normal.z < 0.8f ) continue;
			var spawn = floor.EndPosition + Vector3.Up * 2;
			if ( Scene.Trace.Sphere( 16, spawn + Vector3.Up * 16, spawn + Vector3.Up * 56 ).Run().Hit ||
				sessions.Values.Any( s => s.Pawn.IsValid() && s.Pawn.WorldPosition.Distance( spawn ) < 40 ) ) continue;

			session.State = Phase.Loading;
			var root = new GameObject( false, "Lab Human" );
			root.WorldPosition = spawn;
			var motor = root.Components.Create<CharacterController>();
			motor.Radius = 16;
			motor.Height = 72;
			var stats = root.Components.Create<CharacterStats>();
			stats.Bind( session.Character, peer, updates, savedStats.GetValueOrDefault( session.Character ) );
			session.Pawn = root.Components.Create<CharacterMovement>();
			session.Pawn.Bind( peer, stats.Simulation, motor );
			root.Components.Create<CharacterCamera>();
			root.Components.Create<CloneWardrobe>();
			root.Components.Create<CharacterPresentation>();
			root.Enabled = true;
			if ( Networking.IsActive && !root.NetworkSpawn( new NetworkSpawnOptions
				{ Owner = null, OwnerTransfer = OwnerTransfer.Fixed, OrphanedMode = NetworkOrphaned.Destroy } ) )
			{
				root.Destroy();
				break;
			}
			session.State = Phase.Playing;
			return;
		}
		session.State = Phase.Disconnecting;
		peer.Kick( "Lab spawn failed" );
	}

	internal bool Respawn( CharacterMovement pawn, Physiology simulation, Guid death, Guid request )
	{
		if ( !Authority || !sessions.Values.Any( s => s.Pawn == pawn && s.State == Phase.Playing ) ) return false;
		var old = pawn.WorldPosition;
		try
		{
			return simulation.Respawn( death, request, () =>
			{
				for ( int i = 0; i < 36; i++ )
				{
					var point = WorldPosition + new Vector3( i % 6 - 2, i / 6 - 2, 0 ) * 56;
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

	void Component.INetworkListener.OnDisconnected( Connection peer )
	{
		if ( !Authority || !sessions.Remove( peer, out var session ) ) return;
		session.State = Phase.Disconnecting;
		if ( !session.Pawn.IsValid() ) return;
		savedStats[session.Character] = session.Pawn.GetComponent<CharacterStats>().SaveLab();
		if ( session.Pawn.Mode == Locomotion.Grounded ) lastPositions[session.Character] = session.Pawn.WorldPosition;
		session.Pawn.Unbind();
		session.Pawn.GameObject.Destroy();
	}
}
