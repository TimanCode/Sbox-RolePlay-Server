using System;
using Roleplay.Units;

namespace Roleplay;

[AssetType( Name = "Production Recipe", Extension = "rpcraft", Category = "Roleplay" )]
public sealed class ProductionRecipe : GameResource
{
	public string Product { get; set; }
	public StationKind Station { get; set; }
	public string Unit { get; set; }
	public int Technical { get; set; }
	public int Weapons { get; set; }
	public int Medical { get; set; }
	public int Seconds { get; set; } = 15;

	internal static IEnumerable<ProductionRecipe> Catalog()
	{
		var loaded = new HashSet<string>( StringComparer.OrdinalIgnoreCase );
		foreach ( var entry in ResourceLibrary.GetAll<ProductionRecipe>() )
			if ( entry.ResourcePath?.StartsWith( "recipes/" ) == true && loaded.Add( entry.ResourcePath ) )
				yield return entry;
		foreach ( var file in FileSystem.Mounted.FindFile( "recipes", "*.rpcraft", true ) )
		{
			var path = $"recipes/{file}";
			if ( loaded.Contains( path ) ) continue;
			var recipe = ResourceLibrary.Get<ProductionRecipe>( path );
			if ( recipe == null )
			{
				recipe = new();
				recipe.LoadFromJson( FileSystem.Mounted.ReadAllText( path ) );
			}
			yield return recipe;
		}
	}
}

public sealed class ProductionPoint : Component
{
	[Property] public StationKind Kind { get; set; }
	internal CharacterMovement Operator;
	internal bool Available => !Operator.IsValid();
	internal bool Near( CharacterMovement pawn )
	{
		if ( !Enabled || !pawn.IsValid() || pawn.WorldPosition.Distance( WorldPosition ) > (Kind == StationKind.Loader ? 145 : 110) ) return false;
		var trace = Scene.Trace.Ray( pawn.WorldPosition + Vector3.Up * 45, WorldPosition + Vector3.Up * 23 )
			.IgnoreGameObjectHierarchy( pawn.GameObject ).Run();
		return trace.Hit && trace.GameObject == GameObject;
	}
	internal ProductionPoint Docked() => Scene.GetAllComponents<ProductionPoint>()
		.Where( p => p.Kind == StationKind.Loader && p.Enabled && p.Available &&
			p.WorldPosition.Distance( WorldPosition ) <= 215 && Scene.Trace.Ray( WorldPosition + Vector3.Up * 25,
				p.WorldPosition + Vector3.Up * 22 ).IgnoreGameObjectHierarchy( GameObject ).Run().GameObject == p.GameObject )
		.OrderBy( p => p.WorldPosition.Distance( WorldPosition ) ).FirstOrDefault();
}
