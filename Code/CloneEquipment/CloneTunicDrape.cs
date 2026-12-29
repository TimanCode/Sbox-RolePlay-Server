using System;

namespace CloneWars.Equipment;

/// <summary>Gather the long tunic hem above a raised thigh when kneeling.</summary>
public sealed class CloneTunicDrape : Component
{
	SkinnedModelRenderer tunic;

	protected override void OnEnabled() => tunic = GetComponent<SkinnedModelRenderer>();

	protected override void OnPreRender()
	{
		if ( !tunic.IsValid() || !tunic.Enabled || !tunic.BoneMergeTarget.IsValid() ) return;
		var body = tunic.BoneMergeTarget.SceneModel;
		if ( !body.IsValid() ) return;

		var down = body.GetBoneWorldTransform( "pelvis" ).Position - body.GetBoneWorldTransform( "spine_0" ).Position;
		float Gather( string hip, string knee )
		{
			var thigh = body.GetBoneWorldTransform( knee ).Position - body.GetBoneWorldTransform( hip ).Position;
			float t = Math.Clamp( (Vector3.GetAngle( down, thigh ) - 45f) / 58f, 0f, 1f );
			return t * t * (3f - 2f * t);
		}

		tunic.Morphs.Set( "lift_L", Gather( "leg_upper_L", "leg_lower_L" ) );
		tunic.Morphs.Set( "lift_R", Gather( "leg_upper_R", "leg_lower_R" ) );
	}
}
