namespace Roleplay;

public sealed class UnitWarehouse : Component
{
	[Property] public string UnitId { get; set; } = "ct";
	[Property] public float Range { get; set; } = 100;

	internal bool InReach( CharacterMovement pawn )
	{
		if ( !Enabled || !pawn.IsValid() || pawn.WorldPosition.Distance( WorldPosition ) > Range ) return false;
		var trace = Scene.Trace.Ray( pawn.WorldPosition + Vector3.Up * 48, WorldPosition + Vector3.Up * 40 )
			.IgnoreGameObjectHierarchy( pawn.GameObject ).Run();
		return trace.Hit && trace.GameObject == GameObject;
	}
}
