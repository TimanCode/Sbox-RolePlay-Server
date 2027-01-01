using System;
using Roleplay.Persistence;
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

	static Snapshot Legacy( long account, Guid? character = null )
	{
		if ( !Application.IsDedicatedServer || !CharacterLab.Authority || account <= 0 ) throw new InvalidOperationException();
		Snapshot latest = null;
		for ( int slot = 0; slot < 2; slot++ )
		{
			if ( !FileSystem.Data.FileExists( Path( account, slot, character ) ) ) continue;
			Snapshot candidate;
			try { candidate = Read( account, slot, character ); }
			catch ( Exception error ) { throw new InvalidOperationException( $"Invalid legacy character generation {slot} for {account}", error ); }
			if ( latest != null && latest.Id != candidate.Id ) throw new InvalidOperationException( "Conflicting characters" );
			if ( latest == null || candidate.Generation > latest.Generation ) latest = candidate;
		}
		return latest;
	}

	static readonly Dictionary<string, PostgresStore<Snapshot>> stores = new();
	static readonly Dictionary<string, Snapshot> latest = new();

	internal static void Reset()
	{
		stores.Clear();
		latest.Clear();
	}

	// Keep the old files as a read-only migration source. Resume unfinished imports by key.
	static bool importing;
	internal static void Import()
	{
		var marker = new PostgresStore<ImportMarker>( "migration/characters", () => null );
		importing = marker.Load() == null;
		if ( !importing ) return;
		if ( FileSystem.Data.DirectoryExists( "characters" ) )
		{
			foreach ( var file in FileSystem.Data.FindFile( "characters", "*.json", false ) )
			{
				var parts = file.Split( '/' ).Last().Split( '-' );
				if ( parts.Length is not (2 or 3) || !long.TryParse( parts[0], out var account ) ||
					parts[^1] is not ("0.json" or "1.json") ) continue;
				Guid? id = parts.Length == 3 ? Guid.Parse( parts[1] ) : null;
				if ( Load( account, id ) == null ) throw new InvalidOperationException( "Missing legacy character" );
			}
		}
		marker.Commit( new( 1 ) );
		importing = false;
		Log.Info( $"Imported {latest.Count} character snapshots into PostgreSQL" );
	}

	sealed record ImportMarker( int Schema );

	internal static Snapshot Load( long account, Guid? character = null )
	{
		if ( !Application.IsDedicatedServer || !CharacterLab.Authority || account <= 0 ) throw new InvalidOperationException();
		var key = $"character/{account}/{character:N}";
		if ( latest.TryGetValue( key, out var cached ) ) return cached;
		var store = new PostgresStore<Snapshot>( key, () => importing ? Legacy( account, character ) : null );
		var value = store.Load();
		if ( value != null && (value.Schema != 1 || value.Account != account || value.Id == Guid.Empty ||
			character.HasValue && character != value.Id || value.Save?.Stats?.Character != value.Id ||
			value.Save.Body == null || value.Generation <= 0) ) throw new InvalidOperationException( "Invalid character record" );
		stores[key] = store;
		return latest[key] = value;
	}

	internal static void Store( long account, Guid id, LabSave save, Vector3? position )
	{
		var previous = Load( account, id );
		var key = $"character/{account}/{id:N}";
		var value = new Snapshot( 1, account, id, checked((previous?.Generation ?? 0) + 1), save, position );
		stores[key].Commit( value );
		latest[key] = value;
	}
}
