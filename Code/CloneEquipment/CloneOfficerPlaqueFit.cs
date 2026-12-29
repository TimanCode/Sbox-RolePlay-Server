namespace CloneWars.Equipment;

/// <summary>Seat the rigid armor plaque on the tunic's left breast after the skeletons merge.</summary>
public sealed class CloneOfficerPlaqueFit : Component
{
	// Offset in spine_2 bind space, measured from the plate to the sloped cloth surface.
	static readonly Transform Tunic = new(
		new Vector3( 0.09959f, -3.04575f, 3.05632f ),
		new Rotation( 0.195506f, -0.003781f, -0.044610f, 0.979680f ) );

	SkinnedModelRenderer plaque;

	protected override void OnEnabled() => plaque = GetComponent<SkinnedModelRenderer>();

	protected override void OnPreRender()
	{
		if ( !plaque.IsValid() || !plaque.Enabled || !plaque.BoneMergeTarget.IsValid() ) return;
		var body = plaque.BoneMergeTarget.SceneModel;
		if ( !body.IsValid() || !plaque.SceneModel.IsValid() ) return;

		var spine = body.GetBoneWorldTransform( "spine_2" );
		plaque.SceneModel.SetBoneWorldTransform( plaque.Model.Bones.GetBone( "spine_2" ).Index, spine.ToWorld( Tunic ) );
	}
}
