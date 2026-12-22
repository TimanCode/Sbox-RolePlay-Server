using System;
using Sandbox.Utility;

namespace Roleplay;

// Single-writer dedicated adapter for standalone stats checkpoints only.
internal sealed class StatsFiles : IStatsCommit
{
	public sealed record Generation( uint Checksum, string Payload );
	bool maintenance;

	static string Path( Guid id, int slot ) => $"stats/{id:N}-{slot}.json";

	static Checkpoint Read( Guid id, int slot )
	{
		string path = Path( id, slot );
		if ( !FileSystem.Data.FileExists( path ) ) return null;
		var file = Json.Deserialize<Generation>( FileSystem.Data.ReadAllText( path ) );
		if ( file?.Payload == null || Crc32.FromString( file.Payload ) != file.Checksum ) throw new InvalidOperationException();
		var save = Json.Deserialize<Checkpoint>( file.Payload );
		if ( save?.Character != id || save.Schema != 1 ) throw new InvalidOperationException();
		return save;
	}

	public Checkpoint Latest( Guid id )
	{
		if ( !Application.IsDedicatedServer || !CharacterLab.Authority || maintenance ) throw new InvalidOperationException();
		try
		{
			var a = Read( id, 0 );
			var b = Read( id, 1 );
			return a == null || b?.Revision > a.Revision ? b : a;
		}
		catch { maintenance = true; throw; }
	}

	public bool Commit( Checkpoint checkpoint, AppliedRequest request )
	{
		if ( !Application.IsDedicatedServer || !CharacterLab.Authority || maintenance ) return false;
		try
		{
			FileSystem.Data.CreateDirectory( "stats" );
			var id = checkpoint.Character;
			var old = Latest( id );
			if ( old?.Revision >= checkpoint.Revision ) return false;
			int slot = old == null || Read( id, 0 )?.Revision != old.Revision ? 0 : 1;
			var payload = Json.Serialize( checkpoint );
			var file = new Generation( Crc32.FromString( payload ), payload );
			FileSystem.Data.WriteAllText( Path( id, slot ), Json.Serialize( file ) );
			if ( Read( id, slot )?.Revision != checkpoint.Revision ) throw new InvalidOperationException();
			return true;
		}
		catch { maintenance = true; return false; }
	}
}
