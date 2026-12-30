using System.Collections.Generic;

namespace Roleplay.Units;

public enum ItemKind { Ordinary, Ammo, Weapon, Armor, Clothing, Backpack, Medicine, Document }
public enum EquipmentSlot { None = -1, Helmet, Chest, Belt, Legs, Accessory, Backpack, Other, Visor, Rangefinder, Antenna, Pauldron, Rig, Kama, Holster }

#if SANDBOX
[Sandbox.AssetType( Name = "Inventory Item", Extension = "rpit", Category = "Roleplay" )]
public sealed class ItemDefinition : Sandbox.GameResource
#else
public sealed partial class ItemDefinition
#endif
{
	// Stable key used in saved inventories, independent of the resource path.
	public string Key { get; set; }
	public string Name { get; set; }
	public string Description { get; set; }
	public string AmmoKey { get; set; }
	public string IconPath { get; set; }
	public int Width { get; set; } = 1;
	public int Height { get; set; } = 1;
	public int Grams { get; set; }
	public int Limit { get; set; } = 1;
	public ItemKind Kind { get; set; }
	public EquipmentSlot Equipment { get; set; } = EquipmentSlot.None;
	public int Columns { get; set; }
	public int Rows { get; set; }
	public string Garment { get; set; }
	internal string Tooltip => Kind == ItemKind.Backpack ? Description?.Replace( "{columns}", Columns.ToString() ).Replace( "{rows}", Rows.ToString() ) : Description;
	internal int Slot => (int)Equipment;

#if SANDBOX
	internal static IEnumerable<ItemDefinition> LoadCatalog()
	{
		var loaded = new HashSet<string>( System.StringComparer.OrdinalIgnoreCase );
		foreach ( var definition in Sandbox.ResourceLibrary.GetAll<ItemDefinition>() )
		{
			if ( definition.ResourcePath?.StartsWith( "items/" ) == true && loaded.Add( definition.ResourcePath ) )
				yield return definition;
		}

		// During editor hotload the library may only contain assets opened in the inspector.
		var files = Sandbox.FileSystem.Mounted;
		foreach ( var file in files.FindFile( "items", "*.rpit", true ) )
		{
			var path = $"items/{file}";
			if ( loaded.Contains( path ) ) continue;
			var definition = Sandbox.ResourceLibrary.Get<ItemDefinition>( path );
			if ( definition is null )
			{
				definition = new ItemDefinition();
				definition.LoadFromJson( files.ReadAllText( path ) );
			}
			yield return definition;
		}
	}

	protected override void PostLoad() => Items.Invalidate();
	protected override void PostReload() => Items.Invalidate();
#endif
}
