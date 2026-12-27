namespace Roleplay;

// The graph animates the skeleton. The prop follows the final wrist pose, including locomotion.
public sealed class DatapadGrip : Component
{
	[Property] public Vector3 HoldPosition { get; set; } = new( 18, 0, 48 );
	[Property] public Angles HoldAngles { get; set; } = new( -35, 180, 0 );

	SkinnedModelRenderer body;
	ModelRenderer shell;
	Transform wristToPad;

	protected override void OnStart()
	{
		body = GameObject.Parent?.GetComponent<SkinnedModelRenderer>();
		shell = GetComponent<ModelRenderer>( true );
		shell.Enabled = false;

		// Right wrist and tablet in the reference hold pose on the Human skeleton.
		var wrist = new Transform( new Vector3( 14.83f, -9.01f, 47.65f ), Rotation.From( -5, 16, 90 ) );
		wristToPad = wrist.ToLocal( new Transform( HoldPosition, HoldAngles.ToRotation() ) );
	}

	protected override void OnPreRender()
	{
		if ( !shell.IsValid() ) return;
		if ( body.IsValid() && body.UseAnimGraph && body.Animation.IsValid
			&& (body.Animation.IsTagActive( "pad_visible" ) || body.Animation.IsTagActive( "pad_idle" ))
			&& body.TryGetBoneTransform( "hand_R", out var wrist ) )
		{
			WorldTransform = wrist.ToWorld( wristToPad );
			shell.Enabled = true;
		}
		else shell.Enabled = false;
	}
}
