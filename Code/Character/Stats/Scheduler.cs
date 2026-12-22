using System;
using System.Collections.Generic;
using System.Linq;
using static Roleplay.Profile;

namespace Roleplay;

public sealed class StatUpdateScheduler
{
	readonly List<StatsService> entries = new();
	int cursor;
	public void Register( StatsService service )
	{
		if ( !entries.Contains( service ) ) entries.Add( service );
	}
	public void Remove( StatsService service ) => entries.Remove( service );
	public int Tick( double now, int budget )
	{
		int updates = 0;
		for ( int i = entries.Count; i > 0 && entries.Count > 0 && updates < budget; i-- )
		{
			cursor %= entries.Count;
			var service = entries[cursor++];
			if ( service.Due > now ) continue;
			service.Advance();
			updates++;
		}
		return updates;
	}
}

public sealed partial class StatsService
{
	static bool Running( Definition d, StatView v ) => d.Interval > 0 &&
		(v.Regen > v.Drain && v.Current < v.Maximum || v.Drain > v.Regen && v.Current > d.Range.Min);

	void Schedule()
	{
		Due = double.PositiveInfinity;
		foreach ( var e in state.Effects.Values )
			Due = Math.Min( Due, Math.Min( e.End ?? double.PositiveInfinity, e.Next ?? double.PositiveInfinity ) );
		foreach ( var d in profile.Stats.Values )
		{
			var v = state.Views[d.Id];
			if ( Running( d, v ) ) Due = Math.Min( Due, state.Last[d.Id] + d.Interval );
			else state.Last[d.Id] = lastTime;
		}
	}

	internal void Advance()
	{
		if ( busy ) throw new InvalidOperationException( "Recursive stats access" );
		lastTime = Math.Max( lastTime, Finite( clock() ) );
		if ( lastTime < Due ) return;
		var old = state;
		busy = true;
		try
		{
			var next = new Aggregate( old );
			// Integrate rates up to each expiry. Skip missed pulses, never replay a burst.
			foreach ( double end in old.Effects.Values.Where( e => e.End <= lastTime ).Select( e => e.End.Value ).Distinct().OrderBy( x => x ) )
			{
				Integrate( next, end, true );
				foreach ( var e in old.Effects.Values.Where( e => e.End == end ) ) next.Remove( e.Instance );
				next.Recalculate();
			}
			Integrate( next, lastTime, next.Effects.Values.Any( e => e.Next <= lastTime ) );
			foreach ( var e in next.Effects.Values.Where( e => e.Next <= lastTime ).OrderBy( e => e.Instance ).ToArray() )
			{
				var spec = profile.Effects[e.Id];
				var action = spec.Action;
				if ( next.Enabled( spec ) ) next.Adjust( action.Stat, action.Amount * e.Count );
				next.Effects[e.Instance] = e with { Next = Finite( lastTime + action.Interval ) };
			}
			next.Recalculate();
			next.Revision++;
			state = next;
			Schedule();
		}
		finally { busy = false; }
		Publish( old, state, Guid.NewGuid(), "scheduler" );
	}

	void Integrate( Aggregate next, double now, bool flush )
	{
		foreach ( var d in profile.Stats.Values )
		{
			var id = d.Id;
			double start = next.Last[id];
			if ( now <= start || !flush && now < start + d.Interval ) continue;
			var v = next.Views[id];
			if ( Running( d, v ) ) next.Adjust( id, (v.Regen - v.Drain) * (now - start) );
			next.Last[id] = now;
		}
	}
}
