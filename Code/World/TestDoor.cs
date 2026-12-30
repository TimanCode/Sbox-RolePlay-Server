using System;

namespace Roleplay;

/// <summary>
/// Proximity door used by the test ground map.
/// Lives on the hinge pivot; the leaf is a child centred at (Width / 2, 0, Height / 2).
/// </summary>
public sealed class TestDoor : Component
{
	[Property] public bool Slide { get; set; }
	[Property] public float OpenAngle { get; set; } = 95;
	[Property] public float SlideX { get; set; } = -82;
	[Property] public float SlideY { get; set; }
	[Property] public float Speed { get; set; } = 4;
	[Property] public float Width { get; set; } = 70;
	[Property] public float Height { get; set; } = 102;
	[Property] public float DetectRange { get; set; } = 28;
	[Property] public bool StartOpen { get; set; }

	Vector3 closedPosition;
	Rotation closedRotation;
	float open;
	bool ready;

	protected override void OnStart()
	{
		closedPosition = WorldPosition;
		closedRotation = WorldRotation;
		open = StartOpen ? 1f : 0f;
		ready = true;
		Apply();
	}

	protected override void OnUpdate()
	{
		if ( !ready ) return;

		var occupied = false;
		foreach ( var pawn in Scene.GetAllComponents<CharacterMovement>() )
		{
			if ( !pawn.IsValid() || pawn.Life != Life.Alive ) continue;
			if ( Near( pawn.WorldPosition ) )
			{
				occupied = true;
				break;
			}
		}

		var target = occupied ? 1f : 0f;
		if ( MathF.Abs( target - open ) > 0.0001f )
			open = Math.Clamp( open + MathF.Sign( target - open ) * Speed * Time.Delta, 0f, 1f );
		else
			open = target;

		Apply();
	}

	bool Near( Vector3 worldPoint )
	{
		// Trigger volume stays at the closed pose so the leaf never chases the pawn.
		var local = closedRotation.Inverse * ( worldPoint - closedPosition );
		var pad = MathF.Max( 4f, DetectRange );
		if ( local.x < -pad || local.x > Width + pad ) return false;
		if ( local.y < -pad || local.y > pad ) return false;
		if ( local.z < -8f || local.z > Height ) return false;
		return true;
	}

	void Apply()
	{
		var eased = open * open * ( 3f - 2f * open );
		if ( Slide )
			WorldPosition = closedPosition + closedRotation * new Vector3( SlideX * eased, SlideY * eased, 0f );
		else
			WorldRotation = closedRotation * Rotation.FromYaw( OpenAngle * eased );
	}
}
