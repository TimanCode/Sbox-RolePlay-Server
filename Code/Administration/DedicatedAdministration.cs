using System;
using System.Text.Json;
using Roleplay.Persistence;
using Sandbox.Utility;

namespace Roleplay.Administration;

internal readonly record struct MovementAdminState( bool Hide, bool Fly, Penalty Jail );

public static class DedicatedAdministration
{
	static AdminService service;
	internal static bool Ready => service?.Ready == true;
	static readonly Dictionary<Connection, AdminEndpoint> clients = new();
	static bool Dedicated => Application.IsDedicatedServer && Networking.IsHost;
	public static IAdministrationAccess Access => Dedicated ? service : null;
	public static CommandContext ContextFor( Connection peer ) =>
		Dedicated && peer != null && peer.IsActive && clients.TryGetValue( peer, out var endpoint ) && endpoint.IsValid()
			? endpoint.Actor : null;
	internal static bool Active( Connection peer, string mode ) =>
		Dedicated && service != null && service.Active( ContextFor( peer ), mode );
	internal static MovementAdminState Movement( Connection peer )
	{
		if ( !Dedicated || service == null || peer == null ) return default;
		service.MovementModes( ContextFor( peer ), out bool hide, out bool fly );
		return new( hide, fly, service.Restriction( (long)peer.SteamId, "jail" ) );
	}
	const string Folder = "administration/";
	const string PolicyPath = Folder + "policy.json";

	static string Read( string path ) => FileSystem.Data.FileExists( Folder + path )
		? FileSystem.Data.ReadAllText( Folder + path ) : null;
	static void Write( string path, string value ) => FileSystem.Data.WriteAllText( Folder + path, value );

	static void CheckKeys( JsonElement element, int depth = 0 )
	{
		if ( element.ValueKind != JsonValueKind.Object || depth > 2 ) throw new InvalidOperationException();
		var keys = new HashSet<string>( StringComparer.OrdinalIgnoreCase );
		foreach ( var key in element.EnumerateObject() )
		{
			if ( !keys.Add( key.Name ) ) throw new InvalidOperationException();
			if ( depth == 1 || depth == 0 && key.Name.Equals( "Roles", StringComparison.OrdinalIgnoreCase ) )
				CheckKeys( key.Value, depth + 1 );
		}
		if ( depth == 0 && !keys.SetEquals( ["SchemaVersion", "PolicyVersion", "Roles"] ) ||
			depth == 2 && !keys.SetEquals( ["Allow", "Deny"] ) ) throw new InvalidOperationException();
	}

	static Configuration Config()
	{
		var raw = FileSystem.Data.ReadAllText( PolicyPath );
		if ( raw.Length > 16384 ) throw new InvalidOperationException();
		using var doc = JsonDocument.Parse( raw );
		CheckKeys( doc.RootElement );
		return Json.Deserialize<Configuration>( raw );
	}

	internal static void Start( Func<string, long> resolve, Func<long, string> label )
	{
		if ( !Dedicated || service != null ) return;
		try
		{
			FileSystem.Data.CreateDirectory( "administration" );
			if ( !FileSystem.Data.FileExists( PolicyPath ) && Read( "initialized" ) == null )
				Write( "policy.json", Json.Serialize( Configuration.Initial() ) );
			var legacy = new CommitStore<State>( Read, Write, x => Json.Serialize( x ), x => Json.Deserialize<State>( x ),
				x => Json.Serialize( x ), x => Json.Deserialize<Envelope>( x ), x => Crc32.FromString( x ) );
			var store = new PostgresStore<State>( "admin", legacy.Load );
			var seed = Read( "bootstrap.txt" );
			service = new( store, () => RealTime.NowDouble, Config(), seed == null ? 0 : long.Parse( seed.Trim() ) ) { ResolveNumber = resolve, CharacterLabel = label };
			service.Refresh += Refresh;
			service.Kick = ( id, reason ) => Connection.All.FirstOrDefault( c => c.SteamId == id )?.Kick( reason );
			service.Teleport = Teleport;
			service.Notify += ( id, text ) =>
			{
				foreach ( var pair in clients )
					if ( pair.Value.IsValid() && pair.Value.Actor.Account == id )
						pair.Value.Notify( pair.Key, text );
			};
			service.RoleChanged += change =>
			{
				Log.Info( $"OOC role committed · {change.Correlation}" );
				Refresh( change.Account, "RoleChanged" );
			};
			if ( !service.Ready ) Log.Error( "Administration maintenance" );
		}
		catch { Log.Error( "Administration startup failed. Check dedicated policy and account generations." ); }
	}

	internal static bool EspActive( CommandContext actor ) => Dedicated && service?.Active( actor, "esp" ) == true;

	internal static Penalty Restriction( Connection peer, string kind ) =>
		Dedicated && peer != null ? service?.Restriction( (long)peer.SteamId, kind ) : null;

	static bool Teleport( long mover, long destination )
	{
		CharacterMovement Find( long id ) => clients.Values.FirstOrDefault( e => e.IsValid() && e.Actor.Account == id )
			?.GetComponent<CharacterMovement>();
		var pawn = Find( mover );
		var target = Find( destination );
		return pawn.IsValid() && target.IsValid() && pawn.MoveNear( target );
	}

	internal static void Join( Connection peer, AdminEndpoint endpoint )
	{
		if ( !Dedicated || service == null || clients.ContainsKey( peer ) ) return;
		endpoint.Actor = service.Connect( (long)peer.SteamId, peer.DisplayName );
		if ( endpoint.Actor == null ) return;
		clients.Add( peer, endpoint );
		endpoint.Send( peer, service.View( endpoint.Actor ) );
	}

	static void Refresh( long account ) => Refresh( account, "Stale" );

	static void Refresh( long account, string status )
	{
		foreach ( var pair in clients )
			if ( pair.Value.IsValid() && pair.Value.Actor.Account == account )
				pair.Value.Send( pair.Key, service.View( pair.Value.Actor, status ) );
	}

	internal static void Leave( Connection peer )
	{
		if ( clients.Remove( peer, out var endpoint ) ) service?.Disconnect( endpoint.Actor );
	}

	internal static void Stop()
	{
		clients.Clear();
		service?.Shutdown();
		service = null;
	}

	internal static void Request( AdminEndpoint endpoint, Connection peer, string raw )
	{
		if ( !Dedicated || service == null || peer == null || !peer.IsActive || !clients.TryGetValue( peer, out var own )
			|| endpoint != own || own.Actor.Account != (long)peer.SteamId || !service.Admit( own.Actor ) ) return;
		Intent request = null;
		if ( raw == "own" )
		{
			own.Send( peer, service.View( own.Actor ) );
			return;
		}
		if ( raw is { Length: > 0 and <= 4096 } )
		{
			try { request = Json.Deserialize<Intent>( raw ); }
			catch { /* Malformed requests follow the same bounded denial path. */ }
		}
		own.Send( peer, service.Handle( own.Actor, request ) );
	}

	// Local console only. Never add ConVarFlags.Server, which forwards client commands.
	[ConCmd( "rp_chief" )]
	static void Chief( string operation, string steamId, string reason )
	{
		if ( !Dedicated || service == null || operation is not ("grant" or "remove") ) return;
		if ( !long.TryParse( steamId, out var id ) ) id = service.ResolveNumber( steamId );
		if ( id <= 0 ) return;
		Log.Info( service.Chief( id, operation == "grant", reason ) );
	}

	[ConCmd( "rp_admin_reload" )]
	static void Reload()
	{
		if ( !Dedicated || service == null ) return;
		Configuration config;
		try { config = Config(); }
		catch { config = null; }
		Log.Info( service.Reload( config ) ? "Administration policy activated" : "Administration reload rejected" );
	}
}

public sealed class AdminEndpoint : Component
{
	internal CommandContext Actor;
	internal Projection Current { get; private set; }
	internal int Serial { get; private set; }

	double nextHealth;
	string lastHealth;
	Dictionary<Guid, int> health = new();

	protected override void OnUpdate()
	{
		if ( !Application.IsDedicatedServer || Actor == null || RealTime.NowDouble < nextHealth ) return;
		nextHealth = RealTime.NowDouble + 0.25;
		if ( !DedicatedAdministration.EspActive( Actor ) )
		{
			lastHealth = null;
			return;
		}
		var movement = GetComponent<CharacterMovement>();
		if ( !movement.IsValid() ) return;
		var peer = Connection.All.FirstOrDefault( c => c.Id == movement.Driver );
		if ( DedicatedAdministration.ContextFor( peer ) != Actor ) return;
		var snapshot = new Dictionary<Guid, int>();
		foreach ( var pawn in Scene.GetAllComponents<CharacterMovement>() )
		{
			if ( pawn.Driver == peer.Id || pawn.Driver == Guid.Empty ) continue;
			var reader = pawn.GetComponent<CharacterStats>()?.Reader;
			if ( reader != null && reader.Read( StatId.Health, out var hp ) == Outcome.Ok )
				snapshot[pawn.Driver] = (int)Math.Round( hp.Value );
		}
		var raw = Json.Serialize( snapshot );
		if ( raw == lastHealth ) return;
		lastHealth = raw;
		using ( Rpc.FilterInclude( peer ) ) ReceiveHealth( raw );
	}

	[Rpc.Broadcast( NetFlags.HostOnly | NetFlags.Reliable )]
	void ReceiveHealth( string raw )
	{
		health = Json.Deserialize<Dictionary<Guid, int>>( raw );
	}

	internal string HealthLabel( Guid driver ) => health.TryGetValue( driver, out var value ) ? $"{value} HP" : "… HP";

	internal string Notice { get; private set; }
	internal double NoticeUntil { get; private set; }

	internal void Notify( Connection peer, string text )
	{
		using ( Rpc.FilterInclude( peer ) ) ShowNotice( text );
	}

	[Rpc.Broadcast( NetFlags.HostOnly | NetFlags.Reliable )]
	void ShowNotice( string text )
	{
		Notice = text;
		NoticeUntil = RealTime.NowDouble + 8;
	}

	internal void Send( Connection peer, Projection view )
	{
		if ( view == null ) return;
		if ( view.Modes?.Contains( "esp" ) != true ) lastHealth = null;
		using ( Rpc.FilterInclude( peer ) ) Receive( Json.Serialize( view ) );
	}

	[Rpc.Host]
	void Submit( string raw ) => DedicatedAdministration.Request( this, Rpc.Caller, raw );

	[Rpc.Broadcast( NetFlags.HostOnly | NetFlags.Reliable )]
	void Receive( string raw )
	{
		Current = Json.Deserialize<Projection>( raw );
		if ( Current.Modes?.Contains( "esp" ) != true ) health.Clear();
		if ( Current.Status == "RoleChanged" ) Log.Info( $"Ваша роль OOC изменена на {Current.Role}" );
		Serial++;
	}

	internal void SubmitIntent( Intent request ) => Submit( Json.Serialize( request ) );
	internal void RequestOwn() => Submit( "own" );
}
