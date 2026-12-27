using System;
using Sandbox.Utility;

namespace Roleplay;

internal static class CharacterFiles
{
	public sealed record Snapshot( int Schema, long Account, Guid Id, long Generation, LabSave Save, Vector3? Position );

	static string Path( long account, int slot, Guid? character ) => character.HasValue ? $"characters/{account}-{character:N}-{slot}.json" : $"characters/{account}-{slot}.json";

	static Snapshot Read( long account, int slot, Guid? character )
	{
		var file = Json.Deserialize<StatsFiles.Generation>( FileSystem.Data.ReadAllText( Path( account, slot, character ) ) );
		if ( file?.Payload == null || Crc32.FromString( file.Payload ) != file.Checksum ) throw new InvalidOperationException();
		var entry = Json.Deserialize<Snapshot>( file.Payload );
		if ( entry?.Schema != 1 || entry.Account != account || entry.Id == Guid.Empty || character.HasValue && entry.Id != character || entry.Save?.Stats?.Character != entry.Id ||
			entry.Save.Body == null || entry.Generation <= 0 || entry.Generation % 2 != slot ) throw new InvalidOperationException();
		return entry;
	}

	internal static Snapshot Load( long account, Guid? character = null )
	{
		if ( !Application.IsDedicatedServer || !CharacterLab.Authority || account <= 0 ) throw new InvalidOperationException();
		Snapshot latest = null;
		bool found = false;
		for ( int slot = 0; slot < 2; slot++ )
		{
			if ( !FileSystem.Data.FileExists( Path( account, slot, character ) ) ) continue;
			found = true;
			Snapshot candidate;
			try { candidate = Read( account, slot, character ); }
			catch ( Exception error ) { Log.Warning( $"Unreadable character generation {slot}: {error.Message}" ); continue; }
			if ( latest != null && latest.Id != candidate.Id ) throw new InvalidOperationException( "Conflicting characters" );
			if ( latest == null || candidate.Generation > latest.Generation ) latest = candidate;
		}
		if ( found && latest == null ) throw new InvalidOperationException( "No valid character snapshot" );
		return latest;
	}

	internal static void Store( long account, Guid id, LabSave save, Vector3? position )
	{
		var previous = Load( account, id );
		if ( previous != null && previous.Id != id ) throw new InvalidOperationException();
		long generation = (previous?.Generation ?? 0) + 1;
		int slot = (int)(generation % 2);
		var payload = Json.Serialize( new Snapshot( 1, account, id, generation, save, position ) );
		var file = new StatsFiles.Generation( Crc32.FromString( payload ), payload );
		FileSystem.Data.CreateDirectory( "characters" );
		FileSystem.Data.WriteAllText( Path( account, slot, id ), Json.Serialize( file ) );
		if ( Read( account, slot, id ).Generation != generation ) throw new InvalidOperationException( "Character write failed" );
	}
}
