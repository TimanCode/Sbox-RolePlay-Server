using System;
using System.Collections.Generic;
using System.Linq;
using static Roleplay.Profile;

namespace Roleplay;

public sealed record StoredStat( double Base, double Current, string[] Active, double Pending = 0 );
public sealed record ActiveEffect( Guid Instance, Guid Source, string Id, int Version, int Count, double? End, double? Next );
public sealed record SourceMod( Guid Source, Modifier Mod );
public sealed record AppliedRequest( Request Request, Command[] Commands, Receipt Result );
public sealed record Checkpoint( int Schema, Guid Character, string Profile, int Version, long Revision, DateTime SavedUtc,
	Dictionary<StatId, StoredStat> Values, ActiveEffect[] Effects, SourceMod[] Sources, AppliedRequest[] Requests,
	Dictionary<Guid, Transition> Transitions );
public sealed record Calculation( Parameter Target, double Base, double Added, double Scaled, double Multiplied, double? Override, double Result );

internal sealed class Aggregate
{
	internal long Revision;
	internal readonly Dictionary<StatId, StatView> Views = new();
	internal readonly Dictionary<StatId, HashSet<string>> Active = new();
	internal readonly Dictionary<Guid, ActiveEffect> Effects = new();
	internal readonly Dictionary<(Guid, string), Modifier> Mods = new();
	internal readonly Dictionary<Guid, Transition> Transitions = new();
	internal readonly Dictionary<StatId, double> Last = new();
	internal readonly HashSet<StatId> Dirty = new();
	internal readonly Profile Profile;

	internal Aggregate( Profile profile, double now )
	{
		Profile = profile;
		foreach ( var d in profile.Stats.Values )
		{
			Views[d.Id] = new( d.Base, d.Initial, d.Initial, d.Base, d.Regen, d.Drain, null );
			Active[d.Id] = new();
			Last[d.Id] = now;
			Dirty.Add( d.Id );
		}
	}

	internal Aggregate( Aggregate old )
	{
		Profile = old.Profile;
		Revision = old.Revision;
		Views = new( old.Views );
		Active = old.Active.ToDictionary( x => x.Key, x => new HashSet<string>( x.Value ) );
		Effects = new( old.Effects );
		Mods = new( old.Mods );
		Transitions = new( old.Transitions );
		Last = new( old.Last );
	}

	internal bool Enabled( EffectSpec spec ) => spec.Condition is not StatId input || Active[input].Contains( spec.RequiredThreshold );

	internal void Adjust( StatId id, double delta )
	{
		var v = Views[id];
		Views[id] = v with { Current = Math.Clamp( Finite( v.Current + delta ), Profile.Stats[id].Range.Min, v.Maximum ) };
		Dirty.Add( id );
	}

	internal void Recalculate( bool loading = false )
	{
		foreach ( var id in Profile.Order )
		{
			if ( !Dirty.Contains( id ) && !Profile.Parents[id].Overlaps( Dirty ) ) continue;
			Dirty.Add( id );
			Calculate( id, loading, null );
		}
		Dirty.Clear();
	}

	internal void Calculate( StatId id, bool loading, List<Calculation> trace )
	{
		var d = Profile.Stats[id];
		var old = Views[id];
		var mods = new List<(string Key, Modifier Mod, int Count)>();
		foreach ( var (key, m) in Mods )
			if ( m.Stat == id ) mods.Add( ($"source/{key.Item1}", m, 1) );
		foreach ( var effect in Effects.Values )
		{
			var spec = Profile.Effects[effect.Id];
			if ( !Enabled( spec ) ) continue;
			foreach ( var m in spec.Mods )
				if ( m.Stat == id ) mods.Add( ($"effect/{effect.Source}/{effect.Instance}", m, effect.Count) );
		}
		foreach ( var rule in Profile.Rules )
		{
			if ( rule.Output.Stat != id ) continue;
			double amount = rule.Calculate( input =>
			{
				Require( rule.Inputs.Contains( input ) );
				return Views[input];
			} );
			mods.Add( ("rule/" + rule.Id, rule.Output with { Amount = Finite( amount ) }, 1) );
		}
		mods.Sort( (a,b) => a.Mod.Id == b.Mod.Id ? string.CompareOrdinal( a.Key, b.Key ) : string.CompareOrdinal( a.Mod.Id, b.Mod.Id ) );
		double Resolve( Parameter target, double start, Bounds range )
		{
			double add = 0, percent = 0, factor = 1;
			Modifier winner = null;
			foreach ( var (_, m, count) in mods )
			{
				if ( m.Target != target ) continue;
				switch ( m.Op )
				{
					case Operation.Flat: add = Finite( add + Finite( m.Amount * count ) ); break;
					case Operation.Percent: percent = Finite( percent + Finite( m.Amount * count ) ); break;
					case Operation.Multiply: factor = Finite( factor * Finite( Math.Pow( m.Amount, count ) ) ); break;
					case Operation.Override:
						if ( winner == null || m.Priority > winner.Priority ) winner = m;
						break;
				}
			}
			double added = Finite( start + add );
			double scaled = Finite( added * (1 + percent) );
			double multiplied = Finite( scaled * factor );
			double result = range.Limit( winner?.Amount ?? multiplied );
			trace?.Add( new( target, start, added, scaled, multiplied, winner?.Amount, result ) );
			return result;
		}
		double min = d.Range.Min;
		double max = Resolve( Parameter.Maximum, old.Base, d.Range );
		Require( max > min );
		double current = old.Current;
		if ( !loading && old.Maximum != max && d.Resize == MaxChange.PreserveFraction )
			current = Finite( min + (current - min) / (old.Maximum - min) * (max - min) );
		current = Math.Clamp( current, min, max );
		double value = Resolve( Parameter.Value, current, new( min, max ) );
		string state = null;
		foreach ( var t in d.Thresholds )
		{
			double x = t.Normalized ? Finite( (value - min) / (max - min) ) : value;
			bool active = Active[id].Contains( t.Id );
			bool low = t.Enter < t.Exit;
			if ( active ? (low ? x >= t.Exit : x <= t.Exit) : (low ? x <= t.Enter : x >= t.Enter) )
				active = !active;
			if ( active )
			{
				Active[id].Add( t.Id );
				state ??= t.Id;
			}
			else Active[id].Remove( t.Id );
		}
		Views[id] = new( old.Base, current, value, max, Resolve( Parameter.Regen, d.Regen, d.Rates ),
			Resolve( Parameter.Drain, d.Drain, d.Rates ), state );
	}

	internal void Mark( EffectSpec spec )
	{
		foreach ( var m in spec.Mods ) Dirty.Add( m.Stat );
	}

	internal void Remove( Guid instance )
	{
		if ( Effects.Remove( instance, out var old ) ) Mark( Profile.Effects[old.Id] );
	}

	internal Guid Add( Command c, double now )
	{
		var spec = Profile.Effects[c.Id];
		Require( c.Source != Guid.Empty );
		if ( spec.Duration == 0 )
		{
			Require( Enabled( spec ) );
			Adjust( spec.Action.Stat, spec.Action.Amount );
			return Guid.Empty;
		}
		var old = spec.Policy == Stacking.Independent ? null : Effects.Values.FirstOrDefault( e =>
			spec.Policy == Stacking.Exclusive ? Profile.Effects[e.Id].Group == spec.Group :
			e.Id == spec.Id && (!spec.BySource || e.Source == c.Source) );
		double? end = now + spec.Duration;
		double? pulse = now + spec.Action?.Interval;
		Require( (end == null || Finite( end.Value ) > now) && (pulse == null || Finite( pulse.Value ) > now) );
		var next = new ActiveEffect( Guid.NewGuid(), c.Source, spec.Id, spec.Version, 1, end, pulse );
		if ( old != null )
		{
			switch ( spec.Policy )
			{
				case Stacking.Reject: throw new ArgumentException();
				case Stacking.Refresh:
				case Stacking.Add:
					int count = spec.Policy == Stacking.Add && old.Count < spec.Cap ? old.Count + 1 : old.Count;
					next = old with { Count = count, End = next.End };
					break;
				default:
					var prior = Profile.Effects[old.Id];
					int tie = string.CompareOrdinal( spec.Id, prior.Id );
					if ( prior.Priority > spec.Priority || prior.Priority == spec.Priority &&
						(tie > 0 || tie == 0 && c.Source.CompareTo( old.Source ) > 0) ) return old.Instance;
					Remove( old.Instance );
					break;
			}
		}
		Effects[next.Instance] = next;
		Mark( spec );
		return next.Instance;
	}
}
