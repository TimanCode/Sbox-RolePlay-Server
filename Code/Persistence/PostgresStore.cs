using System;
using System.Collections.Generic;
using System.Text.Json;

namespace Roleplay.Persistence;

// The local supervisor consumes only published requests. A timeout is ambiguous:
// keep the request for replay and never retry it with a new transaction id.
internal static class LocalDatabase
{
	internal static bool Failed { get; private set; }
	internal static void Begin() => Failed = false;

	internal static string Exchange( string name, long version, string payload = null )
	{
		if ( !Application.IsDedicatedServer ) throw new InvalidOperationException();
		try
		{
			var fs = FileSystem.Data;
			fs.CreateDirectory( "pgqueue" );
			var path = $"pgqueue/{Guid.NewGuid():N}";
			fs.WriteAllText( path + ".request", $"{name}\n{version}\n{payload}" );
			fs.WriteAllText( path + ".ready", "1" );
			var start = DateTime.UtcNow;
			while ( !fs.FileExists( path + ".done" ) )
			{
				if ( (DateTime.UtcNow - start).TotalSeconds > 1 )
					throw new InvalidOperationException( $"PostgreSQL timeout for {name}. Start the server via StartServer.bat." );
			}
			var response = fs.ReadAllText( path + ".done" );
			fs.DeleteFile( path + ".done" );
			if ( !response.StartsWith( "ok\n" ) ) throw new InvalidOperationException( "Invalid database response" );
			return response.Substring( 3 );
		}
		catch { Failed = true; throw; }
	}
}

internal sealed class PostgresStore<T>( string name, Func<T> import ) : ICommitStore<T> where T : class
{
	long version;
	string inventory;
	bool uncertain;

	public T Load()
	{
		var reply = LocalDatabase.Exchange( name, 0 );
		int end = reply.IndexOf( '\n' );
		version = long.Parse( reply.Substring( 0, end ) );
		if ( version == 0 )
		{
			var legacy = import();
			if ( legacy != null ) Commit( legacy );
			return legacy;
		}
		var value = Json.Deserialize<T>( reply.Substring( end + 1 ) ) ?? throw new InvalidOperationException();
		if ( value is Units.Snapshot snapshot ) inventory = snapshot.Data.Inventory;
		return value;
	}

	// Diff immutable serialized snapshots, including removals and nested equipment.
	static string Changes( string before, string after )
	{
		if ( before == after ) return null;
		using var old = JsonDocument.Parse( before ?? "{}" );
		using var next = JsonDocument.Parse( after ?? "{}" );
		var delta = new Dictionary<string, Dictionary<string, JsonElement?>>();
		foreach ( var group in next.RootElement.EnumerateObject() )
		{
			var changed = new Dictionary<string, JsonElement?>();
			bool existing = old.RootElement.TryGetProperty( group.Name, out var previous );
			foreach ( var item in group.Value.EnumerateObject() )
				if ( !existing || !previous.TryGetProperty( item.Name, out var prior ) || prior.GetRawText() != item.Value.GetRawText() )
					changed[item.Name] = item.Value;
			if ( existing )
				foreach ( var item in previous.EnumerateObject() )
					if ( !group.Value.TryGetProperty( item.Name, out _ ) ) changed[item.Name] = null;
			delta[group.Name] = changed;
		}
		return JsonSerializer.Serialize( delta );
	}

	// Only membership changes. Leave inventory rows untouched in this transaction.
	internal void CommitArchive( T ledger, PostgresStore<Units.Snapshot> units, Units.Snapshot snapshot )
	{
		if ( uncertain || units.uncertain || units.inventory != snapshot.Data.Inventory ) throw new InvalidOperationException();
		try
		{
			snapshot.Data.Inventory = null;
			var payload = JsonSerializer.Serialize( new { Registry = Json.Serialize( ledger ),
				Units = Json.Serialize( snapshot ), UnitsVersion = units.version } );
			uncertain = units.uncertain = true;
			LocalDatabase.Exchange( "archive", version, payload );
			version++;
			units.version++;
			uncertain = units.uncertain = false;
		}
		finally { snapshot.Data.Inventory = units.inventory; }
	}

	public void Commit( T value ) => Write( value, false );

	public void CommitInventory( T value ) => Write( value, true );

	void Write( T value, bool inventoryOnly )
	{
		if ( uncertain ) throw new InvalidOperationException( "Unconfirmed database write" );
		var units = value as Units.Snapshot;
		var current = units?.Data.Inventory;
		try
		{
			if ( units != null ) units.Data.Inventory = Changes( inventory, current );
			var payload = inventoryOnly ? JsonSerializer.Serialize( new { InventoryDelta = units.Data.Inventory } ) : Json.Serialize( value );
			uncertain = true;
			LocalDatabase.Exchange( name, version, payload );
			uncertain = false;
			version++;
			inventory = current;
		}
		finally { if ( units != null ) units.Data.Inventory = current; }
	}
}
