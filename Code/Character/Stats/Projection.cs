using System;
using System.Collections.Generic;
using System.Linq;

namespace Roleplay;

public sealed record StatsFrame( Guid Character, Projection Kind, Guid Stream, long BaseRevision, long Revision,
	Dictionary<StatId, double> Fields, StatId[] Removed, bool Closed = false );

public sealed class StatsStream
{
	readonly Guid stream = Guid.NewGuid();
	readonly Guid character;
	readonly Projection kind;
	readonly Func<bool> allowed;
	readonly StatId[] fields;
	readonly Dictionary<StatId, double> last = new();
	long revision;
	bool closed;

	// Each stream belongs to one authenticated viewer and one character binding.
	public StatsStream( Guid character, Projection kind, Func<bool> allowed, params StatId[] fields )
	{
		this.character = character;
		this.kind = kind;
		this.allowed = allowed;
		this.fields = kind == Projection.Public ? [] : fields.Distinct().ToArray();
	}

	public StatsFrame Build( StatsService service, bool full = false, bool hudPrecision = false )
	{
		if ( closed || service.Character != character ) return null;
		if ( !allowed() )
		{
			closed = true;
			return new( character, kind, stream, revision, ++revision, new(), last.Keys.ToArray(), true );
		}
		full |= revision == 0;
		Dictionary<StatId, double> changed = null;
		List<StatId> removed = null;
		foreach ( var id in fields )
		{
			if ( service.Read( id, out var view ) != Outcome.Ok )
			{
				if ( last.Remove( id ) ) (removed ??= new()).Add( id );
				continue;
			}
			if ( !full && last.TryGetValue( id, out var previous ) )
			{
				if ( previous == view.Value ) continue;
				// Only the remote HUD displays these slow meters as whole points.
				if ( hudPrecision && id is (StatId.Hunger or StatId.Thirst or StatId.Fatigue)
					&& Math.Round( previous ) == Math.Round( view.Value ) ) continue;
			}
			(changed ??= new()).Add( id, view.Value );
			last[id] = view.Value;
		}
		if ( !full && changed == null && removed == null ) return null;
		return new( character, kind, stream, full ? 0 : revision, ++revision, changed ?? new(), removed?.ToArray() ?? [] );
	}
}

public sealed class StatsCache
{
	readonly Dictionary<StatId, double> values = new();
	Guid character, stream;
	Projection kind;
	long revision;
	public bool TryGet( StatId id, out double value ) => values.TryGetValue( id, out value );

	public void Bind( Guid target, Projection projection, Guid session )
	{
		values.Clear();
		character = target;
		kind = projection;
		stream = session;
		revision = 0;
	}

	// False requests a fresh snapshot. Old or unrelated messages are ignored.
	public bool Receive( StatsFrame frame )
	{
		if ( frame.Stream != stream || frame.Character != character || frame.Kind != kind || frame.Revision <= revision ) return true;
		if ( frame.Closed ) { Bind( default, default, default ); return true; }
		if ( frame.BaseRevision != 0 && frame.BaseRevision != revision ) return false;
		if ( frame.BaseRevision == 0 ) values.Clear();
		foreach ( var id in frame.Removed ) values.Remove( id );
		foreach ( var pair in frame.Fields ) values[pair.Key] = pair.Value;
		revision = frame.Revision;
		return true;
	}
}
