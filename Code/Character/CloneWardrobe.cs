using System;

namespace Roleplay;

/// <summary>Authoritative equipment, independent of the lifetime of player and ragdoll renderers.</summary>
public sealed class CloneWardrobe : Component
{
	// One atomic update per change, including preset swaps and late joins.
	[Sync( SyncFlags.FromHost )] public string Outfit { get; private set; } = "";

	public static IEnumerable<Clothing> Catalog => ResourceLibrary.GetAll<Clothing>().Where( IsClone );

	static bool IsClone( Clothing item )
	{
		if ( item is not { IsError: false, Type: Clothing.ClothingType.Clothing } ) return false;
		if ( item.Tags?.StartsWith( "clone,slot:", StringComparison.Ordinal ) != true ) return false;
		if ( !item.ResourcePath.StartsWith( "models/clones/", StringComparison.Ordinal ) )
			return false;
		var model = item.HumanAltModel;
		if ( string.IsNullOrEmpty( model ) || model != item.Model || !model.EndsWith( ".vmdl", StringComparison.Ordinal ) )
			return false;
		int clothSlash = item.ResourcePath.LastIndexOf( '/' );
		int modelSlash = model.LastIndexOf( '/' );
		return clothSlash > 0 && clothSlash == modelSlash &&
			item.ResourcePath.AsSpan( 0, clothSlash ).SequenceEqual( model.AsSpan( 0, modelSlash ) );
	}

	public static string Slot( Clothing item ) => item.Tags.Split( ',' )[1]["slot:".Length..];

	/// <summary>Resolve only registered garments. Never load a model path supplied by a client.</summary>
	public static Clothing Resolve( string name )
	{
		if ( string.IsNullOrWhiteSpace( name ) || name.Length > 192 ) return null;
		name = name.Trim().ToLowerInvariant().Replace( '\\', '/' );
		if ( name.EndsWith( ".clothing" ) ) name = name[..^9];
		if ( name.EndsWith( ".vmdl" ) ) name = name[..^5];
		if ( name == "clone_underwear" ) name = "clone_undersuit";
		// Unnumbered cadet resources are aliases for the first skin.
		var stem = name[(name.LastIndexOf( '/' ) + 1)..];
		if ( stem is "clone_cadet_red" or "clone_cadet_green" or "clone_cadet_yellow" ) name += "_1";
		// Presets saved before the model folders were reorganized use the old paths.
		if ( name.StartsWith( "models/legions/" ) || name.StartsWith( "models/legion501/" ) ||
		     name.StartsWith( "models/standard_trooper/" ) || name.StartsWith( "models/clone_attachments/" ) )
			name = name[(name.LastIndexOf( '/' ) + 1)..];
		var path = name + ".clothing";
		return Catalog.FirstOrDefault( c => c.ResourceName == name || c.ResourcePath == path );
	}

	public Clothing[] GetEquipped() => Outfit.Split( '|', StringSplitOptions.RemoveEmptyEntries )
		.Select( path => ResourceLibrary.Get<Clothing>( path ) ).Where( IsClone ).ToArray();

	static void Add( List<Clothing> pieces, Clothing item )
	{
		// SlotsUnder and SlotsOver decide replacement. Accessories have neither mask.
		pieces.RemoveAll( old => old == item || !item.CanBeWornWith( old ) );
		pieces.Add( item );
	}

	void Publish( IEnumerable<Clothing> pieces ) =>
		Outfit = string.Join( "|", pieces.Select( c => c.ResourcePath ) );

	public bool Equip( string resourcePath ) => Equip( Resolve( resourcePath ) );

	public bool Equip( Clothing item )
	{
		if ( !Networking.IsHost || !IsClone( item ) ) return false;
		var pieces = GetEquipped().ToList();
		if ( pieces.Contains( item ) ) return true;
		Add( pieces, item );
		Publish( pieces );
		return true;
	}

	public bool LoadPreset( IEnumerable<string> paths )
	{
		if ( !Networking.IsHost || paths == null ) return false;
		var next = new List<Clothing>();
		foreach ( var path in paths )
		{
			var item = Resolve( path );
			if ( item == null ) return false;
			Add( next, item );
		}
		Publish( next );
		return true;
	}

	public bool Unequip( Clothing item ) => RemoveWhere( c => c == item );
	public bool Unequip( string resourcePath ) => Unequip( Resolve( resourcePath ) );
	public bool UnequipSlot( string slot ) => RemoveWhere( c => Slot( c ) == slot );
	public bool Toggle( Clothing item ) => Unequip( item ) || Equip( item );

	bool RemoveWhere( Predicate<Clothing> match )
	{
		if ( !Networking.IsHost ) return false;
		var pieces = GetEquipped().ToList();
		if ( pieces.RemoveAll( match ) == 0 ) return false;
		Publish( pieces );
		return true;
	}

	public void ClearAll()
	{
		if ( Networking.IsHost ) Outfit = "";
	}
}
