using System;
using Roleplay.Persistence;

namespace Roleplay.Administration;

internal record Account( string Role, long Revision );
internal record Audit( Guid Correlation, DateTime Utc, string Action, long Actor, long Target, string Before,
	string After, string Reason, string Outcome, Guid Request, long Policy, Guid Session, double Duration = 0,
	string ActorKind = "System", string ActorRole = null, int Schema = 1 );
internal record Receipt( string Payload, long Revision, Guid Correlation );
internal record State( int Schema, bool Bootstrapped, Dictionary<long, Account> Accounts,
	List<Audit> History, Dictionary<string, Receipt> Results, long PolicyVersion, string PolicyIdentity, Ticket[] Tickets = null, Penalty[] Penalties = null );
internal record Intent( Guid Generation, Guid Request, string Action, long Target = 0, long Revision = 0,
	string Role = "", string Reason = "", Guid Confirmation = default, int Page = 0, int Minutes = 0, string Number = "" );
internal record OnlinePlayer( long Id, string Name, bool CanRead, string Number = "" );
internal record Projection( Guid Generation, string Role, bool Duty, bool CanDuty, bool Read, bool History,
	long Version, string Status, string[] Rows, long Target, long Revision, string[] Choices, Guid Confirmation, Guid Correlation,
	OnlinePlayer[] Players = null, bool MorePlayers = false, string[] Modes = null, Ticket[] Tickets = null,
	bool Queue = false, int TicketPage = 0, bool MoreTickets = false, int OpenCount = 0,
	long Watching = 0, Penalty[] Restrictions = null, bool Online = false );
public record AccountOocRoleChanged( long Account, AdminRole OldRole, AdminRole NewRole, long Revision, Guid Correlation );
public record OocPolicyChanged( long Previous, long Version, Guid Correlation );
public record AdminDutyChanged( CommandContext Actor, bool Active, string Reason, Guid Correlation );
public record AdministrativeAccessRevoked( long Account, long Revision, long PolicyVersion );

internal sealed partial class AdminService : IAdministrationAccess
{
	internal sealed class Session( CommandContext context )
	{
		internal readonly CommandContext Actor = context;
		internal string Name;
		internal long Watching;
		internal readonly HashSet<string> Modes = new();
		internal double? Since;
		internal double Window;
		internal int Count;
		internal bool DenialLogged;
		internal Guid Token;
		internal string Pending;
		internal double Deadline;
		internal bool Subscribed;
	}

	readonly Dictionary<long, Session> sessions = new();
	readonly ICommitStore<State> store;
	readonly Func<double> clock;
	State state;
	Policy policy;
	public bool Ready { get; private set; }
	internal event Action<long> Refresh;
	readonly HashSet<WatchHandle> watches = new();
	internal long DeniedRequests { get; private set; }
	internal long LimitedRequests { get; private set; }
	internal int ActiveDuty => sessions.Values.Count( s => s.Since != null );
	public event Action<AccountOocRoleChanged> RoleChanged;
	public event Action<OocPolicyChanged> PolicyChanged;
	public event Action<AdminDutyChanged> DutyChanged;
	public event Action<AdministrativeAccessRevoked> Revoked;

	internal static bool ValidId( long id ) => id > 76561197960265728L && id <= 76561202255233023L;
	static bool ValidReason( string reason ) => !string.IsNullOrWhiteSpace( reason ) && reason.Length <= 200 && !reason.Any( char.IsControl );
	static AdminRole? Parse( string name )
	{
		foreach ( var role in Policy.Order )
			if ( role.ToString() == name ) return role;
		return null;
	}

	internal AdminService( ICommitStore<State> store, Func<double> clock, Configuration config, long bootstrap )
	{
		this.store = store;
		this.clock = clock;
		state = store.Load() ?? new( 1, false, new(), new(), new(), 0, "" );
		if ( state.Schema != 1 || state.Accounts == null || state.Results == null || state.History == null ||
			state.Accounts.Any( p => !ValidId( p.Key ) || p.Value.Revision < 1 || Parse( p.Value.Role ) == null ) )
			throw new InvalidOperationException();
		policy = new Policy( config );
		var identity = Identity( policy );
		if ( policy.Version < state.PolicyVersion || policy.Version == state.PolicyVersion && identity != state.PolicyIdentity )
			throw new InvalidOperationException();
		Ready = true;
		var recovery = new List<Audit>();
		foreach ( var interval in state.History.Where( x => x.Action == "duty" ).GroupBy( x => x.Session ) )
		{
			var last = interval.Last();
			if ( last.After == "On" )
				recovery.Add( Entry( "duty", last.Actor, last.Actor, "On", "Off", "interrupted" )
					with { Session = last.Session, Utc = last.Utc, ActorKind = "System" } );
		}
		if ( state.PolicyVersion != policy.Version ) recovery.Add( Entry( "policy", 0, 0 ) );
		if ( recovery.Count > 0 )
			Save( state with { PolicyVersion = policy.Version, PolicyIdentity = identity }, recovery.ToArray() );
		if ( Ready && bootstrap != 0 && !state.Bootstrapped )
		{
			if ( !ValidId( bootstrap ) || state.Accounts.Values.Any( x => x.Role == "Chief" ) ) throw new InvalidOperationException();
			Chief( bootstrap, true, "bootstrap", true );
		}
	}

	static string Identity( Policy p ) => string.Join( "|", Policy.Order.Select( r => string.Join( ",", p.Permissions( r ) ) ) );
	Audit Entry( string action, long actor, long target, string before = "", string after = "", string reason = "",
		string outcome = "OK", Guid request = default, double duration = 0 ) =>
		new( Guid.NewGuid(), DateTime.UtcNow, action, actor, target, before, after, reason, outcome, request,
			policy.Version, sessions.GetValueOrDefault( actor )?.Actor.Generation ?? default, duration,
			actor != 0 ? "Account" : action is "chief" or "policy" ? "Console" : "System", GetRole( actor )?.ToString() );

	bool Save( State next, params Audit[] records )
	{
		if ( !Ready ) return false;
		var history = new List<Audit>( state.History );
		history.AddRange( records );
		next = next with { History = history };
		try { store.Commit( next ); }
		catch
		{
			Ready = false;
			foreach ( var s in sessions.Values.ToArray() )
			{
				s.Since = null;
				Invalidate( s );
			}
			return false;
		}
		state = next;
		return true;
	}

	public AdminRole? GetRole( long account ) => Ready && state.Accounts.TryGetValue( account, out var a ) ? Parse( a.Role ) : null;
	public int? GetAdminLevel( long account ) => (int?)GetRole( account );
	public bool IsAdmin( long account ) => GetRole( account ) > AdminRole.Player;
	public bool HasPermission( long account, string permission ) => GetRole( account ) is { } role && policy.Allows( role, permission );
	public bool IsOnAdminDuty( long account ) => Ready && sessions.GetValueOrDefault( account )?.Since != null;

	sealed class WatchHandle( AdminService owner, CommandContext actor, long target, Action cancel ) : IDisposable
	{
		internal bool Affected( long account ) => actor.Account == account || target == account;
		public void Dispose() => owner.watches.Remove( this );
		internal void Cancel()
		{
			if ( owner.watches.Remove( this ) ) cancel();
		}
	}

	public IDisposable Watch( CommandContext actor, AdminAction action, long target, Action cancel )
	{
		if ( cancel == null || !CanTarget( actor, target, action ).Allowed ) return null;
		var handle = new WatchHandle( this, actor, target, cancel );
		watches.Add( handle );
		return handle;
	}

	void CancelWatches( long id )
	{
		foreach ( var watch in watches.Where( w => w.Affected( id ) ).ToArray() )
			watch.Cancel();
	}
	public Decision CanTarget( CommandContext actor, long target, AdminAction action ) =>
		action == AdminAction.Duty ? new( false, "Denied" ) : Evaluate( actor, action, target );

	public Decision Evaluate( CommandContext actor, AdminAction action, long? target = null )
	{
		if ( actor == null || !Ready || sessions.GetValueOrDefault( actor.Account )?.Actor != actor || !IsAdmin( actor.Account ) )
			return new( false, "Denied" );
		var id = actor.Account;
		var role = GetRole( id );
		bool allowed = action switch
		{
			AdminAction.Duty => target == null && HasPermission( id, Policy.Duty ),
			AdminAction.Read => role >= AdminRole.DepChief && HasPermission( id, Policy.Read ),
			AdminAction.Manage => target != null && role >= AdminRole.DepChief && HasPermission( id, Policy.Manage ),
			AdminAction.CharacterNumber => target != null && HasPermission( id, Policy.CharacterNumber ),
			AdminAction.CharacterArchive => target != null && HasPermission( id, Policy.CharacterArchive ),
			AdminAction.History => HasPermission( id, Policy.History ),
			_ when Policy.UnitPermissions.TryGetValue( action, out var key ) => HasPermission( id, key ),
			_ => false
		};
		if ( action != AdminAction.Duty && !IsOnAdminDuty( id ) ) allowed = false;
		if ( target.HasValue && !(GetRole( target.Value ) < role) ) allowed = false;
		return new( allowed, allowed ? "OK" : "Denied" );
	}

	internal CommandContext Connect( long id, string name = "" )
	{
		if ( !Ready || !ValidId( id ) || sessions.ContainsKey( id ) ) return null;
		if ( !state.Accounts.ContainsKey( id ) && !Save( state with
			{ Accounts = new( state.Accounts ) { [id] = new( "Player", 1 ) } }, Entry( "register", 0, id ) ) ) return null;
		var actor = new CommandContext( id, Guid.NewGuid() );
		sessions.Add( id, new( actor ) { Name = name } );
		return actor;
	}

	internal void Disconnect( CommandContext actor, string reason = "disconnect" )
	{
		if ( actor == null || sessions.GetValueOrDefault( actor.Account )?.Actor != actor ) return;
		var s = sessions[actor.Account];
		if ( s.Since != null ) SetDuty( s, false, reason, default );
		sessions.Remove( actor.Account );
		StopWatching( actor.Account );
		Invalidate( s );
	}

	internal void Shutdown()
	{
		foreach ( var s in sessions.Values.ToArray() ) Disconnect( s.Actor, "shutdown" );
		Ready = false;
	}

	void Invalidate( Session s, bool refresh = true )
	{
		s.Watching = 0;
		s.Modes.Clear();
		s.Pending = null;
		s.Token = default;
		s.Subscribed = false;
		var id = s.Actor.Account;
		CancelWatches( id );
		Revoked?.Invoke( new( id, state.Accounts[id].Revision, policy.Version ) );
		if ( refresh ) Refresh?.Invoke( id );
	}

	Audit DutyEnd( Session s, string reason ) => Entry( "duty", s.Actor.Account, s.Actor.Account,
		"On", "Off", reason, duration: Math.Max( 0, clock() - s.Since.Value ) );

	string SetDuty( Session s, bool on, string reason, Guid request )
	{
		if ( on == s.Since.HasValue ) return "OK";
		var id = s.Actor.Account;
		var record = on ? Entry( "duty", id, id, "Off", "On", reason, request: request )
			: DutyEnd( s, reason ) with { Request = request };
		if ( !Save( state, record ) ) return "Maintenance";
		s.Since = on ? clock() : null;
		if ( !on ) Invalidate( s );
		DutyChanged?.Invoke( new( s.Actor, on, reason, record.Correlation ) );
		return "OK";
	}

	internal bool Reload( Configuration config )
	{
		if ( !Ready ) return false;
		Policy next;
		try { next = new( config ); }
		catch { return RejectPolicy(); }
		if ( next.Version <= policy.Version ) return RejectPolicy();
		var change = Entry( "policy", 0, 0, policy.Version.ToString(), next.Version.ToString() ) with { Policy = next.Version };
		var records = new List<Audit> { change };
		foreach ( var s in sessions.Values )
			if ( s.Since != null && !next.Allows( GetRole( s.Actor.Account ).Value, Policy.Duty ) )
				records.Add( DutyEnd( s, "policy" ) );
		if ( !Save( state with { PolicyVersion = next.Version, PolicyIdentity = Identity( next ) }, records.ToArray() ) ) return false;
		var old = policy.Version;
		policy = next;
		foreach ( var record in records.Skip( 1 ) ) CloseDuty( record );
		foreach ( var s in sessions.Values.ToArray() ) Invalidate( s );
		PolicyChanged?.Invoke( new( old, policy.Version, change.Correlation ) );
		return true;
	}

	internal bool RejectPolicy()
	{
		Save( state, Entry( "policy", 0, 0, outcome: "Invalid" ) );
		return false;
	}

	void CloseDuty( Audit record )
	{
		var s = sessions[record.Actor];
		s.Since = null;
		DutyChanged?.Invoke( new( s.Actor, false, record.Reason, record.Correlation ) );
	}

	internal string Chief( long id, bool grant, string reason ) => Chief( id, grant, reason, false );

	string Chief( long id, bool grant, string reason, bool bootstrap )
	{
		if ( !Ready ) return "Maintenance";
		var old = GetRole( id );
		if ( !ValidId( id ) || !ValidReason( reason ) || !bootstrap && old == null || (old == AdminRole.Chief) == grant )
		{
			Save( state, Entry( "chief", 0, id, outcome: "Denied" ) );
			return "Denied";
		}
		return Change( 0, id, grant ? AdminRole.Chief : AdminRole.Player, reason, default, null, null ).Status;
	}

	(string Status, Guid Correlation) Change( long actor, long target, AdminRole role, string reason, Guid request, string key, string payload )
	{
		var prior = state.Accounts.GetValueOrDefault( target ) ?? new Account( "Player", 0 );
		var updated = new Account( role.ToString(), prior.Revision + 1 );
		var record = Entry( actor == 0 ? "chief" : "role", actor, target, prior.Role, updated.Role, reason, request: request );
		var records = new List<Audit> { record };
		var session = sessions.GetValueOrDefault( target );
		if ( session?.Since != null && !policy.Allows( role, Policy.Duty ) ) records.Add( DutyEnd( session, "role" ) );
		var next = state with { Accounts = new( state.Accounts ) { [target] = updated }, Bootstrapped = state.Bootstrapped || actor == 0 };
		if ( key != null ) next = next with { Results = new( state.Results ) { [key] = new( payload, updated.Revision, record.Correlation ) } };
		if ( !Save( next, records.ToArray() ) ) return ("Maintenance", default);
		if ( records.Count > 1 ) CloseDuty( records[1] );
		if ( session != null ) Invalidate( session, false );
		else CancelWatches( target );
		StopWatching( target );
		RoleChanged?.Invoke( new( target, Parse( prior.Role ).Value, role, updated.Revision, record.Correlation ) );
		foreach ( var other in sessions.Values.Where( x => x.Subscribed && x.Actor.Account != actor ).ToArray() )
		{
			other.Subscribed = false;
			other.Pending = null;
			Refresh?.Invoke( other.Actor.Account );
		}
		return ("OK", record.Correlation);
	}
}


