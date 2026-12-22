using System;
using System.Collections.Generic;
using System.Linq;
using static Roleplay.Profile;

namespace Roleplay;

public sealed record AuditEntry( Guid Character, Request Request, DateTime TimeUtc, Receipt Result, Command[] Actions,
	Dictionary<StatId, StatView> Before, Dictionary<StatId, StatView> After );
public sealed record Diagnostics( Checkpoint State, Dictionary<StatId, StatId[]> Dependencies, Calculation[] Trace );
public interface IStatsCommit
{
	// A shared writer must commit the entire request, including other participants, or none of it.
	bool Commit( Checkpoint checkpoint, AppliedRequest request );
}

public sealed partial class StatsService : IStatsReader, IStatsCommands
{
	readonly Profile profile;
	readonly Func<double> clock;
	readonly Func<Request, bool, bool> authorize;
	readonly Action<AuditEntry> audit;
	readonly IStatsCommit writer;
	readonly Dictionary<Guid, AppliedRequest> requests = new();
	Aggregate state;
	bool busy;
	double lastTime;
	public Guid Character { get; }
	public long Revision => state.Revision;
	public double Due { get; private set; }
	public event Action<StatEvent> Changed;

	public StatsService( Guid character, Profile profile, Func<double> clock, Func<Request, bool, bool> authorize,
		IStatsCommit writer = null, Action<AuditEntry> audit = null )
	{
		Require( character != Guid.Empty && clock != null && authorize != null );
		Character = character;
		this.profile = profile;
		this.clock = clock;
		this.authorize = authorize;
		this.writer = writer;
		this.audit = audit;
		lastTime = Finite( clock() );
		state = new( profile, lastTime );
		state.Recalculate();
		Schedule();
	}

	internal StatView CurrentView( StatId id ) => state.Views[id];

	public Outcome Read( StatId id, out StatView value )
	{
		Advance();
		return state.Views.TryGetValue( id, out value ) ? Outcome.Ok : Outcome.NotSupported;
	}

	public IReadOnlyDictionary<StatId, StatView> Snapshot()
	{
		Advance();
		return new Dictionary<StatId, StatView>( state.Views );
	}

	public Diagnostics Inspect( Request request, StatId stat )
	{
		if ( request == null || !request.Admin || !authorize( request, false ) || !profile.Stats.ContainsKey( stat ) ) return null;
		var save = Save();
		var trace = new List<Calculation>();
		new Aggregate( state ).Calculate( stat, false, trace );
		return new( save, profile.Parents.ToDictionary( x => x.Key, x => x.Value.ToArray() ), trace.ToArray() );
	}

	// Commands are serialized on the simulation thread. Rules cannot re-enter this service.
	public Receipt Apply( Request request, params Command[] commands ) => ApplyBatch( request, commands, null, false );

	// Lab simulation is committed in memory together with the stat batch before observers run.
	internal Receipt ApplyBatch( Request request, Command[] commands, Action commit, bool periodic )
	{
		if ( busy ) return new( Outcome.Conflict, Revision );
		if ( request == null || !authorize( request, true ) || request.Admin && audit == null )
		{
			var denied = new Receipt( Outcome.Denied, Revision );
			if ( request?.Admin == true ) audit?.Invoke( new( Character, request, DateTime.UtcNow, denied, commands, null, null ) );
			return denied;
		}
		Advance();
		var before = state;
		Receipt result;
		busy = true;
		try
		{
			if ( (commit != null || periodic) && writer != null ) return new( Outcome.Denied, Revision );
			result = Execute( request, commands, periodic );
			if ( result.Status == Outcome.Ok && before != state ) commit?.Invoke();
		}
		catch ( ArgumentException ) { result = new( Outcome.Invalid, Revision ); }
		finally { busy = false; }
		var after = state;
		if ( request.Admin ) audit( new( Character, request, DateTime.UtcNow, result, commands?.ToArray(), new( before.Views ), new( after.Views ) ) );
		if ( before != after ) Publish( before, after, request.Correlation, request.Reason );
		return result;
	}

	Receipt Execute( Request r, Command[] commands, bool periodic )
	{
		Require( r.RequestId != Guid.Empty && r.Correlation != Guid.Empty && !string.IsNullOrWhiteSpace( r.Actor ) &&
			!string.IsNullOrWhiteSpace( r.Reason ) && commands is { Length: > 0 } );
		if ( requests.TryGetValue( r.RequestId, out var saved ) )
			return saved.Request == r && saved.Commands.SequenceEqual( commands ) ? saved.Result : new( Outcome.Conflict, Revision );
		if ( r.Expected.HasValue && r.Expected != Revision ) return new( Outcome.Conflict, Revision );
		var next = new Aggregate( state );
		// Settle the elapsed part at the old rate before changing any inputs.
		Integrate( next, lastTime, true );
		Guid instance = default;
		StatId? target = null;
		foreach ( var c in commands )
		{
			Require( c != null && double.IsFinite( c.Amount ) );
			if ( c.Kind is ActionKind.Adjust or ActionKind.SetBase or ActionKind.Restore )
			{
				if ( !profile.Stats.ContainsKey( c.Stat ) ) return new( Outcome.NotSupported, Revision );
				target = c.Stat;
			}
			switch ( c.Kind )
			{
				case ActionKind.Adjust: next.Adjust( c.Stat, c.Amount ); break;
				case ActionKind.SetBase:
					var d = profile.Stats[c.Stat];
					Require( d.Range.Contains( c.Amount ) && c.Amount > d.Range.Min );
					next.Views[c.Stat] = next.Views[c.Stat] with { Base = c.Amount };
					next.Dirty.Add( c.Stat );
					break;
				case ActionKind.Restore:
					next.Views[c.Stat] = next.Views[c.Stat] with { Current = profile.Stats[c.Stat].Initial };
					next.Dirty.Add( c.Stat );
					break;
				case ActionKind.Apply:
					if ( c.Id == null || !profile.Effects.ContainsKey( c.Id ) ) return new( Outcome.NotSupported, Revision );
					instance = next.Add( c, lastTime );
					break;
				case ActionKind.RemoveEffect:
					Require( c.Token != Guid.Empty );
					next.Remove( c.Token );
					break;
				case ActionKind.Upsert:
					Require( c.Source != Guid.Empty );
					profile.Validate( c.Modifier );
					var key = (c.Source, c.Modifier.Id);
					if ( next.Mods.TryGetValue( key, out var prior ) ) next.Dirty.Add( prior.Stat );
					next.Mods[key] = c.Modifier;
					next.Dirty.Add( c.Modifier.Stat );
					break;
				case ActionKind.RemoveModifier:
				case ActionKind.RemoveSource:
					Require( c.Source != Guid.Empty && (c.Kind == ActionKind.RemoveSource || !string.IsNullOrWhiteSpace( c.Id )) );
					foreach ( var k in next.Mods.Keys.Where( k => k.Item1 == c.Source && (c.Kind == ActionKind.RemoveSource || k.Item2 == c.Id) ).ToArray() )
					{
						next.Dirty.Add( next.Mods[k].Stat );
						next.Mods.Remove( k );
					}
					if ( c.Kind == ActionKind.RemoveSource )
						foreach ( var e in next.Effects.Values.Where( e => e.Source == c.Source ).ToArray() ) next.Remove( e.Instance );
					break;
				case ActionKind.Lifecycle:
					Require( c.Token != Guid.Empty && Enum.IsDefined( c.Life ) );
					if ( next.Transitions.TryGetValue( c.Token, out var life ) )
					{
						Require( life == c.Life );
						if ( commands.Length == 1 ) return new( Outcome.Ok, Revision );
						return new( Outcome.Conflict, Revision );
					}
					next.Transitions.Add( c.Token, c.Life );
					foreach ( var reset in profile.Resets.Where( x => x.On == c.Life ) )
					{
						next.Views[reset.Stat] = next.Views[reset.Stat] with { Current = reset.Current };
						next.Dirty.Add( reset.Stat );
					}
					foreach ( var e in next.Effects.Values.Where( e => profile.Effects[e.Id].RemoveOn.Contains( c.Life ) ).ToArray() )
						next.Remove( e.Instance );
					break;
				default: return new( Outcome.Invalid, Revision );
			}
		}
		next.Recalculate();
		next.Revision++;
		var result = new Receipt( Outcome.Ok, next.Revision, instance,
			target.HasValue ? state.Views[target.Value] : null, target.HasValue ? next.Views[target.Value] : null );
		var record = periodic ? null : new AppliedRequest( r, commands.ToArray(), result );
		if ( writer != null )
		{
			var checkpoint = Capture( next, record );
			if ( !writer.Commit( checkpoint, record with { Commands = record.Commands.ToArray() } ) )
				return new( Outcome.CommitFailed, Revision );
		}
		if ( !periodic ) requests.Add( r.RequestId, record );
		state = next;
		Schedule();
		return result;
	}

	void Publish( Aggregate old, Aggregate next, Guid correlation, string reason )
	{
		if ( Changed == null ) return;
		void Emit( ChangeKind kind, StatId? id = null, ActiveEffect effect = null, string key = null ) =>
			Changed?.Invoke( new( Character, next.Revision, Guid.NewGuid(), correlation, reason, kind, id,
				id.HasValue ? old.Views[id.Value] : null, id.HasValue ? next.Views[id.Value] : null,
				effect?.Instance ?? default, effect?.Source ?? default, key ?? effect?.Id ) );
		foreach ( var id in profile.Order )
		{
			var a = old.Views[id];
			var b = next.Views[id];
			if ( a != b ) Emit( ChangeKind.Stat, id );
			if ( a.Maximum != b.Maximum || a.Regen != b.Regen || a.Drain != b.Drain ) Emit( ChangeKind.Parameters, id );
			foreach ( var t in profile.Stats[id].Thresholds )
				if ( old.Active[id].Contains( t.Id ) != next.Active[id].Contains( t.Id ) )
					Emit( next.Active[id].Contains( t.Id ) ? ChangeKind.Enter : ChangeKind.Exit, id, key: t.Id );
		}
		foreach ( var e in old.Effects.Values )
			if ( !next.Effects.ContainsKey( e.Instance ) ) Emit( ChangeKind.Removed, effect: e );
		foreach ( var e in next.Effects.Values )
			if ( !old.Effects.TryGetValue( e.Instance, out var previous ) || previous.Count != e.Count || previous.End != e.End )
				Emit( ChangeKind.Applied, effect: e );
		foreach ( var token in next.Transitions.Keys.Except( old.Transitions.Keys ) ) Emit( ChangeKind.Lifecycle, key: token.ToString() );
	}
}
