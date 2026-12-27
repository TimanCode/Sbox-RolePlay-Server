using System;

namespace Roleplay;

// One local rig per animated body. Clothing inherits the finished bones by bone merge.
public sealed class CloneWeaponRig( SkinnedModelRenderer body )
{
	ModelRenderer main, second;
	CloneWeaponCatalog.Entry item;
	float releaseTime;
	public float SupportWeight { get; private set; }
	public Vector3 SupportTarget { get; private set; }
	public ModelRenderer Weapon => main;
	public ModelRenderer Offhand => second;
	public static readonly Vector3 Palm = new( 3.4f, 0, 1.55f );

	internal static ModelRenderer Prop( GameObject parent, string name, Model model )
	{
		var go = new GameObject( parent, false, name );
		go.NetworkMode = NetworkMode.Never;
		var prop = go.Components.Create<ModelRenderer>();
		prop.Model = model;
		prop.Enabled = false;
		go.Enabled = true;
		return prop;
	}

	public void Equip( CloneWeapon id )
	{
		if ( item.Id == id ) return;
		Reset();
		if ( main.IsValid() ) main.GameObject.Destroy();
		if ( second.IsValid() ) second.GameObject.Destroy();
		main = second = null;
		item = CloneWeaponCatalog.Get( id );
		if ( item.Id == CloneWeapon.None ) return;
		main = Prop( body.GameObject, "Weapon R", Model.Load( item.Path ) );
		if ( item.Dual ) second = Prop( body.GameObject, "Weapon L", main.Model );
	}

	public void Reset()
	{
		if ( main.IsValid() ) main.Enabled = false;
		if ( second.IsValid() ) second.Enabled = false;
		SupportWeight = releaseTime = 0;
	}

	Transform Grip( Transform wrist, bool left )
	{
		var local = new Vector3( 3.75f + item.GripForward, item.GripHeight, left ? 1.38f : -1.38f );
		var basis = item.Wrist( left );
		return new Transform( wrist.PointToWorld( local ), wrist.Rotation * basis.Inverse, wrist.Scale );
	}

	public void Update( float dt, bool datapad )
	{
		if ( !main.IsValid() ) return;
		if ( !body.Enabled || !body.UseAnimGraph || !body.Animation.IsValid ||
			!body.TryGetBoneTransformAnimation( "hand_R", out var wrist ) )
		{
			Reset();
			return;
		}

		var anim = body.Animation;
		bool pad = datapad || anim.IsTagActive( "pad_visible" ) || anim.IsTagActive( "pad_idle" )
			|| anim.IsTagActive( "pad_draw" ) || anim.IsTagActive( "pad_holster" );
		var anchor = Grip( wrist, false );
		main.WorldTransform = item.Mount( main.Model, anchor );
		main.Enabled = !pad && !anim.IsTagActive( "throw_release" );
		if ( second.IsValid() && body.TryGetBoneTransformAnimation( "hand_L", out var left ) )
		{
			second.WorldTransform = item.Mount( second.Model, Grip( left, true ) );
			second.Enabled = !pad;
		}
		if ( !item.Support ) return;

		bool reload = anim.IsTagActive( item.ReleaseTag );
		releaseTime = Math.Clamp( releaseTime + dt * (pad || reload ? -12 : 7), 0, 1 );
		SupportWeight = releaseTime * releaseTime * (3 - 2 * releaseTime);
		if ( SupportWeight <= 0 ) return;

		// The compact DC-15S has only a trigger socket. Use its short fore-end.
		SupportTarget = item.Id == CloneWeapon.DC15S
			? anchor.PointToWorld( new Vector3( 6, 0, 1 ) )
			: item.SocketWorld( main.Model, main.WorldTransform, "grip_L" );
		var orientation = anchor.Rotation * (item.Id switch
		{
			CloneWeapon.Z6 => Rotation.From( 12, -53, 174 ),
			CloneWeapon.RPS6 => Rotation.From( -26, -55, 8 ),
			CloneWeapon.DC15S => Rotation.From( -24, -77, 9 ),
			CloneWeapon.DC17m => Rotation.From( -21, -64, 9 ),
			CloneWeapon.Defibrillator => Rotation.From( -5, -24, 87 ),
			_ => Rotation.From( -9, -46, 8 )
		});
		Solve( SupportTarget - orientation * (Palm * anchor.Scale), orientation );
	}

	void Solve( Vector3 goal, Rotation handRotation )
	{
		if ( !body.TryGetBoneTransformAnimation( "arm_upper_L", out var upper ) ||
			!body.TryGetBoneTransformAnimation( "arm_lower_L", out var lower ) ||
			!body.TryGetBoneTransformAnimation( "hand_L", out var hand ) ) return;

		var a = lower.Position - upper.Position;
		var b = hand.Position - lower.Position;
		var reach = Vector3.Lerp( hand.Position, goal, SupportWeight ) - upper.Position;
		if ( reach.Length < 0.001f || a.Length < 0.01f || b.Length < 0.01f ) return;
		var axis = reach.Normal;
		float distance = Math.Clamp( reach.Length, MathF.Abs( a.Length - b.Length ) + .001f, a.Length + b.Length - .001f );
		float along = (a.LengthSquared - b.LengthSquared + distance * distance) / (2 * distance);
		// Project the authored elbow into the new bend plane. Never stretch either bone.
		var pole = a - axis * a.Dot( axis );
		if ( pole.Length < .001f )
			pole = axis.Cross( MathF.Abs( axis.z ) < .9f ? Vector3.Up : Vector3.Left );
		var elbow = axis * along + pole.Normal * MathF.Sqrt( MathF.Max( 0, a.LengthSquared - along * along ) );
		var forearm = axis * distance - elbow;
		var swing = Rotation.FromToRotation( b.Normal, forearm.Normal );
		var endRotation = Rotation.Slerp( hand.Rotation, handRotation, SupportWeight );
		// Commit just this subtree to the current evaluated pose. Persistent scene
		// overrides also cause Human to recompute the spine and displace the trigger wrist.
		var sm = body.SceneModel;
		void Set( string name, Vector3 pos, Rotation rotation ) =>
			sm.SetBoneWorldTransform( body.Model.Bones.GetBone( name ).Index, new Transform( pos, rotation, upper.Scale ) );

		var upperRotation = Rotation.FromToRotation( a.Normal, elbow.Normal ) * upper.Rotation;
		Set( "arm_upper_L", upper.Position, upperRotation );
		Set( "arm_lower_L", upper.Position + elbow, swing * lower.Rotation );
		Set( "hand_L", upper.Position + axis * distance, endRotation );
		// Apply only the additional axial wrist twist to the sleeve. Fingers inherit the
		// original animated hand-local rotations, including the trigger and thumb.
		if ( body.TryGetBoneTransformAnimation( "arm_lower_L_twist1", out var twist ) )
		{
			var delta = endRotation * (swing * hand.Rotation).Inverse;
			var axial = new Vector3( delta.x, delta.y, delta.z ).Dot( forearm.Normal );
			var halfAngle = MathF.Atan2( axial, delta.w ) * (180 / MathF.PI);
			if ( halfAngle > 90 ) halfAngle -= 180;
			if ( halfAngle < -90 ) halfAngle += 180;
			Set( "arm_lower_L_twist1", upper.Position + elbow + forearm * .5f,
				Rotation.FromAxis( forearm.Normal, halfAngle ) * swing * twist.Rotation );
		}
		var finalHand = new Transform( upper.Position + axis * distance, endRotation, hand.Scale );
		var finalUpper = new Transform( upper.Position, upperRotation, upper.Scale );
		var finalLower = new Transform( upper.Position + elbow, swing * lower.Rotation, lower.Scale );
		void Follow( BoneCollection.Bone bone, Transform oldParent, Transform newParent )
		{
			if ( !body.TryGetBoneTransformAnimation( bone, out var raw ) ) return;
			sm.SetBoneWorldTransform( bone.Index, newParent.ToWorld( oldParent.ToLocal( raw ) ) );
			foreach ( var child in bone.Children ) Follow( child, oldParent, newParent );
		}
		foreach ( var child in body.Model.Bones.GetBone( "hand_L" ).Children ) Follow( child, hand, finalHand );
		foreach ( var child in body.Model.Bones.GetBone( "arm_upper_L" ).Children )
			if ( child.Name != "arm_lower_L" ) Follow( child, upper, finalUpper );
		foreach ( var child in body.Model.Bones.GetBone( "arm_lower_L" ).Children )
			if ( child.Name != "hand_L" && child.Name != "arm_lower_L_twist1" ) Follow( child, lower, finalLower );
	}
}
