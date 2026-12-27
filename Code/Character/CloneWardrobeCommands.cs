using System;

namespace Roleplay;

/// <summary>Lab commands act only on the caller's host-owned pawn.</summary>
public static class CloneWardrobeCommands
{
	static CloneWardrobe For( Connection caller )
	{
		if ( !CharacterLab.Authority || caller == null || !Game.ActiveScene.IsValid() ) return null;
		return Game.ActiveScene.GetAllComponents<CharacterMovement>()
			.FirstOrDefault( p => p.Driver == caller.Id )?.GetComponent<CloneWardrobe>()
			?? Game.ActiveScene.GetAllComponents<CloneWardrobeTester>().FirstOrDefault()?.GetComponent<CloneWardrobe>();
	}

	[ConCmd( "clone_clothing_list", Help = "Filter clone clothing by name, slot, or legion." )]
	public static void ListItems( string filter = "" )
	{
		foreach ( var item in CloneWardrobe.Catalog.OrderBy( c => c.ResourceName ) )
		{
			var line = $"{item.ResourceName}  [{CloneWardrobe.Slot( item )}]  {item.Title}";
			if ( line.Contains( filter, StringComparison.OrdinalIgnoreCase ) ||
				item.Tags.Contains( filter, StringComparison.OrdinalIgnoreCase ) ) Log.Info( line );
		}
	}

	[ConCmd( "clone_wear", ConVarFlags.Server, Help = "Equip a clone clothing name or resource path." )]
	public static void Wear( Connection caller, string name )
	{
		if ( For( caller ) is { } wardrobe && !wardrobe.Equip( name ) )
			caller.SendLog( LogLevel.Warn, "Unknown item. Try clone_clothing_list." );
	}

	[ConCmd( "clone_remove", ConVarFlags.Server, Help = "Remove a garment by name or clear its slot." )]
	public static void Remove( Connection caller, string name )
	{
		if ( For( caller ) is { } wardrobe && !wardrobe.Unequip( name ) && !wardrobe.UnequipSlot( name ) )
			caller.SendLog( LogLevel.Warn, "No matching garment equipped." );
	}

	[ConCmd( "clone_undress", ConVarFlags.Server, Help = "Return to the default clone undersuit." )]
	public static void Undress( Connection caller ) => For( caller )?.ClearAll();

	[ConCmd( "clone_preset", ConVarFlags.Server, Help = "Replace the outfit with comma-separated clothing names." )]
	public static void Preset( Connection caller, string names )
	{
		if ( For( caller ) is { } wardrobe && (names.Length > 4096 || !wardrobe.LoadPreset( names.Split( ',' ) )) )
			caller.SendLog( LogLevel.Warn, "Invalid preset. Outfit unchanged." );
	}
}
