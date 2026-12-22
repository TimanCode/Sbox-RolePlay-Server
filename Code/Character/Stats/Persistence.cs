using System;
using System.Collections.Generic;
using System.Linq;
using static Roleplay.Profile;

namespace Roleplay;

public sealed partial class StatsService
{
	public Checkpoint Save()
	{
		Advance();
		return Capture( state, null );
	}

	Checkpoint Capture( Aggregate data, AppliedRequest extra )
	{
		var history = requests.Values.ToList();
		if ( extra != null ) history.Add( extra );
		return new( 1, Character, profile.Id, profile.Version, data.Revision, DateTime.UtcNow,
			data.Views.ToDictionary( x => x.Key, x => new StoredStat( x.Value.Base, x.Value.Current, data.Active[x.Key].ToArray(),
				Running( profile.Stats[x.Key], x.Value ) ? lastTime - data.Last[x.Key] : 0 ) ),
			data.Effects.Values.Select( x => x with { End = x.End - lastTime, Next = x.Next - lastTime } ).ToArray(),
			data.Mods.Select( x => new SourceMod( x.Key.Item1, x.Value ) ).ToArray(),
			history.Select( x => x with { Commands = x.Commands.ToArray() } ).ToArray(), new( data.Transitions ) );
	}

	// Restore only into a fresh aggregate. Unknown schema/profile requires an explicit migration.
	public void Load( Checkpoint save, bool restart, DateTime utc, IEnumerable<SourceMod> rebuilt = null,
		Func<Guid, bool> externalSource = null, Func<StatId, double> rebuildValue = null )
	{
		Require( !busy && Revision == 0 && requests.Count == 0 && save != null && save.Schema == 1 &&
			save.Character == Character && save.Profile == profile.Id && save.Version == profile.Version &&
			save.Revision >= 0 && save.Revision < long.MaxValue && save.SavedUtc.Kind == DateTimeKind.Utc &&
			utc.Kind == DateTimeKind.Utc && save.Values?.Count == profile.Stats.Count && save.Effects != null &&
			save.Sources != null && save.Requests != null && save.Transitions != null );
		double elapsed = Math.Max( 0, (utc - save.SavedUtc).TotalSeconds );
		double now = Finite( clock() );
		var next = new Aggregate( profile, now ) { Revision = save.Revision + 1 };
		foreach ( var d in profile.Stats.Values )
		{
			Require( save.Values.TryGetValue( d.Id, out var item ) && item != null && item.Active != null &&
				item.Active.All( id => d.Thresholds.Any( t => t.Id == id ) ) && d.Range.Contains( item.Base ) &&
				item.Base > d.Range.Min && d.Range.Contains( item.Current ) );
			var policy = restart ? d.Restart : d.Reconnect;
			Require( Finite( item.Pending ) >= 0 && item.Pending <= d.Interval );
			if ( policy == Offline.Freeze ) next.Last[d.Id] = now - item.Pending;
			double current = policy switch
			{
				Offline.Reset => d.Initial,
				Offline.Progress => d.Range.Limit( item.Current + elapsed * (d.Regen - d.Drain) ),
				Offline.Rebuild when rebuildValue != null => rebuildValue( d.Id ),
				Offline.Freeze => item.Current,
				_ => throw new ArgumentException( "Missing authoritative source" )
			};
			Require( d.Range.Contains( current ) );
			next.Views[d.Id] = next.Views[d.Id] with { Base = item.Base, Current = current };
			if ( policy != Offline.Reset ) next.Active[d.Id].UnionWith( item.Active );
		}
		foreach ( var e in save.Effects )
		{
			Require( e != null && e.Instance != Guid.Empty && e.Source != Guid.Empty && e.Id != null && profile.Effects.ContainsKey( e.Id ) );
			var spec = profile.Effects[e.Id];
			Require( spec.Version == e.Version && e.Count > 0 && e.Count <= (spec.Policy == Stacking.Add ? spec.Cap : 1) &&
				spec.Duration != 0 && e.End.HasValue == spec.Duration.HasValue && e.Next.HasValue == (spec.Action != null) &&
				(e.End == null || Finite( e.End.Value ) > 0 && e.End <= spec.Duration + 1e-8) &&
				(e.Next == null || Finite( e.Next.Value ) > 0 && e.Next <= spec.Action.Interval + 1e-8) );
			var policy = restart ? spec.Restart : spec.Reconnect;
			if ( policy is Timing.Drop or Timing.Rebuild ) continue;
			double offset = policy == Timing.WallClock ? elapsed : 0;
			if ( e.End <= offset ) continue;
			next.Effects.Add( e.Instance, e with { End = now + (e.End - offset),
				Next = e.Next <= offset ? now + spec.Action.Interval : now + (e.Next - offset) } );
		}
		foreach ( var m in save.Sources.Where( x => externalSource?.Invoke( x.Source ) != true ).Concat( rebuilt ?? [] ) )
		{
			Require( m.Source != Guid.Empty );
			profile.Validate( m.Mod );
			next.Mods.Add( (m.Source, m.Mod.Id), m.Mod );
		}
		foreach ( var (id, life) in save.Transitions )
		{
			Require( id != Guid.Empty && Enum.IsDefined( life ) );
			next.Transitions.Add( id, life );
		}
		var history = new Dictionary<Guid, AppliedRequest>();
		foreach ( var item in save.Requests )
		{
			Require( item?.Request != null && item.Request.RequestId != Guid.Empty && item.Commands is { Length: > 0 } &&
				item.Result?.Status == Outcome.Ok && item.Result.Revision <= save.Revision );
			history.Add( item.Request.RequestId, item with { Commands = item.Commands.ToArray() } );
		}
		next.Recalculate( true );
		foreach ( var pair in history ) requests.Add( pair.Key, pair.Value );
		lastTime = now;
		state = next;
		Schedule();
	}
}
