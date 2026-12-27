using System;

namespace CloneWars.Equipment;

/// <summary>Gather the back of each panel as the heel swings up behind the knee.</summary>
public sealed class CloneKamaDrape : Component
{
	SkinnedModelRenderer cloth;

	protected override void OnEnabled() => cloth = GetComponent<SkinnedModelRenderer>();

	protected override void OnPreRender()
	{
		if ( !cloth.IsValid() || !cloth.Enabled || !cloth.BoneMergeTarget.IsValid() ) return;
		var body = cloth.BoneMergeTarget.SceneModel;
		if ( !body.IsValid() ) return;

		float left = Bend( body, "leg_upper_L", "leg_lower_L", "ankle_L" );
		float right = Bend( body, "leg_upper_R", "leg_lower_R", "ankle_R" );
		// During a long stride the trailing boot can also reach the opposite inner edge.
		cloth.Morphs.Set( "lift_L", Lift( MathF.Max( left, right * 0.65f ) ) );
		cloth.Morphs.Set( "lift_R", Lift( MathF.Max( right, left * 0.65f ) ) );
	}

	static float Bend( SceneModel body, string hip, string knee, string ankle )
	{
		var pivot = body.GetBoneWorldTransform( knee ).Position;
		return Vector3.GetAngle( pivot - body.GetBoneWorldTransform( hip ).Position,
			body.GetBoneWorldTransform( ankle ).Position - pivot );
	}

	static float Lift( float degrees )
	{
		float t = Math.Clamp( (degrees - 12f) / 63f, 0f, 1f );
		return t * t * (3f - 2f * t);
	}
}
