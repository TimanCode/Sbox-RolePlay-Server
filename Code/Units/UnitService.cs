using System;
using System.Collections.Generic;
using System.Linq;
using Roleplay.Persistence;

namespace Roleplay.Units;

internal sealed partial class UnitService
{
	readonly Dictionary<string, Definition> definitions = new();
	readonly ICommitStore<Snapshot> store;
	readonly IPersonnel personnel;
	readonly IAccess access;
	readonly IInventory inventory;
	readonly Dictionary<Guid, Invitation> invites = new();
	readonly object gate = new();
	Snapshot state;
	bool blocked, busy, projectionPending;
	public event Action<Audit> Committed;

	static void Require( bool valid, string code = "PermissionDenied" )
	{
		if ( !valid ) throw new UnitError( code );
	}

	public UnitService( IEnumerable<Definition> units, ICommitStore<Snapshot> store,
		IPersonnel personnel, IAccess access, IInventory inventory = null )
	{
		this.store = store;
		this.personnel = personnel;
		this.access = access;
		this.inventory = inventory;
		Require( personnel != null && access != null, "DependencyUnavailable" );
		foreach ( var u in units )
		{
			Require( !string.IsNullOrWhiteSpace( u.Id ) && !string.IsNullOrWhiteSpace( u.Name )
				&& u.MaxMass > 0 && u.Deputies >= 0 && u.Ranks is { Length: > 0 }
				&& u.Ranks.All( r => !string.IsNullOrWhiteSpace( r ) && personnel.Order( r ).HasValue )
				&& u.Ranks.Distinct().Count() == u.Ranks.Length && access.KnownPolicy( u.Policy )
				&& definitions.TryAdd( u.Id, u with { Ranks = u.Ranks.ToArray() } ), "InvalidDefinition" );
		}
		if ( personnel.BaseUnit is { } home )
			Require( definitions.TryGetValue( home, out var ct ) &&
				definitions.Values.All( d => d.Ranks.All( ct.Ranks.Contains ) ), "InvalidBaseUnit" );
		state = store.Load() ?? new Snapshot { Schema = 1 };
		Require( state.Schema == 1 && state.Units.Keys.All( definitions.ContainsKey )
			&& state.Revision >= 0 && state.Data != null, "MigrationRequired" );
		bool changed = false;
		foreach ( var id in definitions.Keys )
			changed |= state.Units.TryAdd( id, new( Guid.NewGuid() ) );
		foreach ( var id in ArchivedCharacters( state ) )
			changed |= CleanupArchived( state, id );
		Validate( state );
		if ( inventory != null )
		{
			var previous = state.Data.Inventory;
			foreach ( var (id, unit) in state.Units )
				inventory.EnsureWarehouse( state.Data, id, unit.Container );
			changed |= previous != state.Data.Inventory;
		}
		Reconcile();
		Require( !projectionPending, "MigrationRequired" );
		if ( changed ) store.Commit( state );
	}

	void Reconcile()
	{
		try
		{
			inventory?.Reconcile( state.Data.Inventory );
			projectionPending = false;
		}
		catch { projectionPending = true; }
	}

	IEnumerable<Guid> ArchivedCharacters( Snapshot s )
	{
		var candidates = new HashSet<Guid>( s.Members.Keys );
		if ( s.Data.Grades != null ) candidates.UnionWith( s.Data.Grades.Keys );
		foreach ( var p in s.Requests.Values.Where( p => p.Status == "Pending" ) )
		{
			candidates.Add( p.Character );
			if ( p.From != Guid.Empty ) candidates.Add( p.From );
			if ( p.To != Guid.Empty ) candidates.Add( p.To );
		}
		return candidates.Where( access.Archived );
	}

	bool CleanupArchived( Snapshot s, Guid id )
	{
		if ( id == Guid.Empty ) return false;
		bool changed = s.Members.Remove( id );
		if ( s.Data?.Grades?.Remove( id ) == true ) changed = true;
		foreach ( var (key, petition) in s.Requests.ToArray() )
		{
			if ( petition.Status != "Pending" ) continue;
			if ( petition.Character == id )
			{
				s.Requests[key] = petition with { Status = "Cancelled" };
				changed = true;
				continue;
			}
			bool from = petition.From == id, to = petition.To == id;
			if ( !from && !to ) continue;
			s.Requests[key] = petition with { From = from ? default : petition.From, To = to ? default : petition.To };
			changed = true;
		}
		return changed;
	}

	Snapshot Copy( Snapshot s ) => new()
	{
		Schema = s.Schema, Revision = s.Revision, Units = new( s.Units ), Members = new( s.Members ),
		Requests = new( s.Requests ), History = new( s.History ),
		Data = new() { Inventory = s.Data.Inventory, Personnel = s.Data.Personnel,
			Grades = s.Data.Grades == null ? new() : new( s.Data.Grades ) }
	};

	public void ArchiveCharacter( Guid id, Action<ICommitStore<Snapshot>, Snapshot> persist = null )
	{
		if ( id == Guid.Empty ) return;
		lock ( gate )
		{
			Require( !blocked && !busy, "DependencyUnavailable" );
			var next = Copy( state );
			var archived = ArchivedCharacters( next ).Append( id ).ToHashSet();
			void DropInvites()
			{
				foreach ( var invitation in invites.Values.Where( i => archived.Contains( i.From.Character ) || archived.Contains( i.To.Character ) ).ToArray() )
					invites.Remove( invitation.Id );
			}
			bool changed = false;
			foreach ( var other in archived )
				changed |= CleanupArchived( next, other );
			if ( !changed && persist == null )
			{
				DropInvites();
				Refresh();
				return;
			}
			// Unit revisions count unit commands. The archive is audited in the character ledger.
			Validate( next );
			try
			{
				if ( persist != null ) persist( store, next );
				else store.Commit( next );
			}
			catch
			{
				blocked = true;
				DropInvites();
				Refresh();
				if ( persist != null ) throw;
				return;
			}
			state = next;
			DropInvites();
			Refresh();
		}
	}

	void Validate( Snapshot s )
	{
		if ( personnel is Personnel )
			Require( s.Data.Personnel == null && s.Data.Grades.Count == s.Members.Count &&
				s.Data.Grades.Keys.All( s.Members.ContainsKey ), "MigrationRequired" );
		var containers = new HashSet<Guid>();
		foreach ( var (id, unit) in s.Units )
		{
			var members = s.Members.Values.Where( m => m.Unit == id );
			Require( unit.Container != Guid.Empty && containers.Add( unit.Container ) && unit.Technical >= 0
				&& unit.Weapons >= 0 && unit.Medical >= 0 && members.Count( m => m.Position == Position.Commander ) <= 1
				&& members.Count( m => m.Position == Position.Deputy ) <= definitions[id].Deputies, "MigrationRequired" );
		}
		foreach ( var (id, member) in s.Members )
			Require( id != Guid.Empty && definitions.ContainsKey( member.Unit ) && Enum.IsDefined( member.Position )
				&& definitions[member.Unit].Ranks.Contains( personnel.Rank( s.Data, id ) ), "InvalidRank" );
		foreach ( var (id, member) in s.Members )
			Require( !access.Archived( id ), "NoActiveCharacter" );
		foreach ( var (id, p) in s.Requests )
			Require( id == p.Id && definitions.ContainsKey( p.Source ) && (p.Destination == null || definitions.ContainsKey( p.Destination ))
				&& (p.Status != "Pending" || s.Members.GetValueOrDefault( p.Character )?.Unit == p.Source), "RequestConflict" );
		foreach ( var p in s.Requests.Values.Where( p => p.Status == "Pending" ) )
			Require( !access.Archived( p.Character ) && (p.From == Guid.Empty || !access.Archived( p.From ))
				&& (p.To == Guid.Empty || !access.Archived( p.To )), "NoActiveCharacter" );
		Require( s.History.Count == s.Revision && !s.History.Where( (e,i) => e.Revision != i + 1 ).Any(), "InvalidHistory" );
	}

	bool Can( Snapshot s, Guid who, string unit, string permission )
	{
		if ( !s.Members.TryGetValue( who, out var m ) || m.Unit != unit ) return false;
		var rank = personnel.Rank( s.Data, who );
		if ( inventory is InventoryStore && permission is ("unit.warehouse.deposit" or "unit.warehouse.withdraw") )
			return m.Position == Position.Commander || s.Units[unit].WarehouseRanks?.Contains( rank ) == true;
		return access.Evaluate( who, rank, m.Position, definitions[unit], permission );
	}

	public Result Execute( Actor actor, Command c )
	{
		lock ( gate )
		{
			if ( blocked || busy ) return new( "DependencyUnavailable" );
			busy = true;
			try
			{
				Require( actor?.Account != null && access.Current( actor ), "NotAuthenticated" );
				Require( !access.Archived( actor.Character ), "NoActiveCharacter" );
				Require( c != null && c.Request != Guid.Empty && Enum.IsDefined( c.Action ) && access.Admit( actor, c ) );
				if ( projectionPending ) Reconcile();
				Require( !projectionPending, "DependencyUnavailable" );
				var prior = state.History.LastOrDefault( e => e.Command.Request == c.Request &&
					e.Actor.Account.Account == actor.Account.Account && e.Actor.Character == actor.Character );
				if ( prior != null )
				{
					Require( prior.Command == c, "DuplicateRequestMismatch" );
					return prior.Result;
				}
				var next = new Snapshot
				{
					Schema = state.Schema, Revision = checked(state.Revision + 1),
					Units = new( state.Units ), Members = new( state.Members ), Requests = new( state.Requests ),
					Data = new() { Inventory = state.Data.Inventory, Personnel = state.Data.Personnel, Grades = new( state.Data.Grades ) },
					History = new( state.History )
				};
				var pending = new Dictionary<Guid, Invitation>( invites );
				var entry = Apply( next, pending, actor, c );
				next.History.Add( entry );
				Validate( next );
				try { store.Commit( next ); }
				catch
				{
					// The redo marker may already be durable. Retry this same request after recovery.
					blocked = true;
					Refresh();
					return new( "CommitOutcomeUnknown", c.Request );
				}
				state = next;
				invites.Clear();
				foreach ( var pair in pending ) invites.Add( pair.Key, pair.Value );
				Refresh();
				if ( entry.Command.Action is Operation.Deposit or Operation.Withdraw or Operation.Credit or Operation.Extract or Operation.AdjustWarehouse )
					Reconcile();
				foreach ( var handler in Committed?.GetInvocationList() ?? [] )
					try { ((Action<Audit>)handler)( entry ); } catch { }
				return entry.Result;
			}
			catch ( Exception error )
			{
				var code = error is UnitError ? error.Message : "DependencyUnavailable";
				try { access.Denied( actor, c, code ); } catch { }
				return new( code );
			}
			finally { busy = false; }
		}
	}
}
