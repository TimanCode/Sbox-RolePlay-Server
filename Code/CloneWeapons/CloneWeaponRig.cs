using System;

namespace Roleplay;

// One local rig per animated body. Clothing inherits the finished bones by bone merge.
public sealed class CloneWeaponRig( SkinnedModelRenderer body )
{
	ModelRenderer main, second, cell;
	CloneWeaponCatalog.Entry item;
	float releaseTime, heavyTime;
	public float SupportWeight { get; private set; }
	public Vector3 SupportTarget { get; private set; }
	public ModelRenderer Weapon => main;
	public ModelRenderer Offhand => second;
	public bool HasFinalPose => SupportWeight > 0 || (main.IsValid() && main.Enabled);
	public static readonly Vector3 Palm = new( 3.65f, 0, 1.85f );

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
		if ( item == CloneWeaponCatalog.Get( id ) ) return;
		Reset();
		if ( main.IsValid() ) main.GameObject.Destroy();
		if ( second.IsValid() ) second.GameObject.Destroy();
		if ( cell.IsValid() ) cell.GameObject.Destroy();
		main = second = cell = null;
		item = CloneWeaponCatalog.Get( id );
		if ( item.Id == CloneWeapon.None ) return;
		main = Prop( body.GameObject, "Weapon R", Model.Load( item.Path ) );
		if ( id == CloneWeapon.Z6 )
			cell = Prop( body.GameObject, "Z-6 power cell", Model.Load( "models/weapons/attachments/mag_standard_cell/mag_standard_cell.vmdl" ) );
		if ( item.Dual ) second = Prop( body.GameObject, "Weapon L", main.Model );
	}

	public void Reset()
	{
		if ( main.IsValid() ) main.Enabled = false;
		if ( second.IsValid() ) second.Enabled = false;
		if ( cell.IsValid() ) cell.Enabled = false;
		SupportWeight = releaseTime = heavyTime = 0;
	}

	Transform Grip( Transform wrist, bool left )
	{
		var local = item.PalmCenter( left );
		var basis = item.Wrist( left );
		return new Transform( wrist.PointToWorld( local ), wrist.Rotation * basis.Inverse, wrist.Scale );
	}

	// Wardrobe only. Keep the recorded arm motion intact, without combat IK.
	internal void PreviewSequence( bool twoHanded )
	{
		if ( !main.IsValid() ) return;
		void Mount( ModelRenderer prop, string hand, bool left )
		{
			var bone = body.Model.Bones.GetBone( hand );
			prop.Enabled = bone != null;
			if ( !prop.Enabled ) return;
			var wrist = body.SceneModel.GetBoneWorldTransform( bone.Index );
			var grip = Grip( wrist, left );
			var mount = item.Mount( prop.Model, grip );
			if ( twoHanded && item.Support && !left )
			{
				var support = body.SceneModel.GetBoneWorldTransform( body.Model.Bones.GetBone( "hand_L" ).Index );
				var from = item.SocketWorld( prop.Model, mount, "grip_L" ) - grip.Position;
				var to = support.PointToWorld( Palm ) - grip.Position;
				if ( from.Length > 1 && to.Length > 1 )
				{
					grip.Rotation = Rotation.FromToRotation( from.Normal, to.Normal ) * grip.Rotation;
					mount = item.Mount( prop.Model, grip );
				}
			}
			prop.WorldTransform = mount;
		}
		Mount( main, "hand_R", false );
		if ( second.IsValid() ) Mount( second, "hand_L", true );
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
		// Human copies the ring finger onto the little finger after graph evaluation.
		// Preserve the shorter digit's own curl, especially on the medical tools.
		if ( main.Enabled ) RestorePinky( "R" );
		if ( second.IsValid() && body.TryGetBoneTransformAnimation( "hand_L", out var left ) )
		{
			second.WorldTransform = item.Mount( second.Model, Grip( left, true ) );
			second.Enabled = !pad;
		}
		if ( main.Enabled && !item.Support ) RestorePinky( "L" );
		if ( !item.Support ) return;

		bool stdReload = anim.IsTagActive( item.ReleaseTag );
		bool bf2Reload = item.Bf2ReleaseTag != item.ReleaseTag && anim.IsTagActive( item.Bf2ReleaseTag );
		bool reload = stdReload || bf2Reload;
		if ( cell.IsValid() )
		{
			heavyTime = stdReload ? heavyTime + dt : 0;
			// Keep both contacts through the descent. Release only on the ground.
			if ( stdReload ) reload = heavyTime is >= 1.36f and < 3.32f;
			cell.Enabled = !pad && (heavyTime is >= 1.65f and < 2.2f or >= 2.39f and < 3.04f);
			if ( cell.Enabled && body.TryGetBoneTransformAnimation( "hand_L", out var swap ) )
				cell.WorldTransform = swap.ToWorld( new Transform( new Vector3( 4, 0, 1.6f ), Rotation.FromPitch( 90 ), .73f ) );
		}
		releaseTime = Math.Clamp( releaseTime + dt * (pad || reload ? -12 : 7), 0, 1 );
		SupportWeight = releaseTime * releaseTime * (3 - 2 * releaseTime);
		if ( SupportWeight <= 0 ) return;

		SupportTarget = item.SocketWorld( main.Model, main.WorldTransform, "grip_L" );
		var orientation = anchor.Rotation * (item.Id switch
		{
			CloneWeapon.Z6 => Rotation.From( 4, -15, 178 ),
			CloneWeapon.BactaBandage => Rotation.From( 0, -90, 0 ),
			CloneWeapon.Defibrillator => Rotation.From( -5, -24, 87 ),
			_ => Rotation.From( -6, -72, 4 )
		});
		Solve( SupportTarget - orientation * (Palm * anchor.Scale), orientation );
	}

	void RestorePinky( string side )
	{
		for ( int i = 0; i < 3; ++i )
		{
			var bone = body.Model.Bones.GetBone( $"finger_pinky_{i}_{side}" );
			if ( body.TryGetBoneTransformAnimation( bone, out var raw ) )
				body.SceneModel.SetBoneWorldTransform( bone.Index, raw );
		}
	}

	void Solve( Vector3 goal, Rotation handRotation )
	{
		if ( !body.TryGetBoneTransformAnimation( "arm_upper_L", out var upper ) ||
			!body.TryGetBoneTransformAnimation( "arm_lower_L", out var lower ) ||
			!body.TryGetBoneTransformAnimation( "hand_L", out var hand ) ) return;

		var a = lower.Position - upper.Position;
		var b = hand.Position - lower.Position;
		var target = Vector3.Lerp( hand.Position, goal, SupportWeight );
		var shoulder = upper.Position;
		var reach = target - shoulder;
		if ( reach.Length < 0.001f || a.Length < 0.01f || b.Length < 0.01f ) return;

		var sm = body.SceneModel;
		void Set( string name, Vector3 pos, Rotation rotation ) =>
			sm.SetBoneWorldTransform( body.Model.Bones.GetBone( name ).Index, new Transform( pos, rotation, upper.Scale ) );

		// Protract the clavicle just enough for the longest guards. Solve the
		// shoulder on its own arc so neither the forearm nor clavicle stretches.
		float span = a.Length + b.Length - .04f * upper.Scale.x;
		if ( reach.Length > span && body.TryGetBoneTransformAnimation( "clavicle_L", out var clavicle ) )
		{
			var from = shoulder - clavicle.Position;
			var line = target - clavicle.Position;
			var radial = from - line.Normal * from.Dot( line.Normal );
			if ( radial.Length > .001f && line.Length > .001f )
			{
				float x = Math.Clamp( (line.LengthSquared + from.LengthSquared - span * span) /
					(2 * line.Length), -from.Length, from.Length );
				var to = line.Normal * x + radial.Normal * MathF.Sqrt( MathF.Max( 0, from.LengthSquared - x * x ) );
				Set( "clavicle_L", clavicle.Position, Rotation.FromToRotation( from.Normal, to.Normal ) * clavicle.Rotation );
				shoulder = clavicle.Position + to;
				reach = target - shoulder;
			}
		}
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
		var upperRotation = Rotation.FromToRotation( a.Normal, elbow.Normal ) * upper.Rotation;
		Set( "arm_upper_L", shoulder, upperRotation );
		Set( "arm_lower_L", shoulder + elbow, swing * lower.Rotation );
		Set( "hand_L", shoulder + axis * distance, endRotation );
		// Apply only the additional axial wrist twist to the sleeve. Fingers inherit the
		// original animated hand-local rotations, including the trigger and thumb.
		if ( body.TryGetBoneTransformAnimation( "arm_lower_L_twist1", out var twist ) )
		{
			var delta = endRotation * (swing * hand.Rotation).Inverse;
			var axial = new Vector3( delta.x, delta.y, delta.z ).Dot( forearm.Normal );
			var halfAngle = MathF.Atan2( axial, delta.w ) * (180 / MathF.PI);
			if ( halfAngle > 90 ) halfAngle -= 180;
			if ( halfAngle < -90 ) halfAngle += 180;
			Set( "arm_lower_L_twist1", shoulder + elbow + forearm * .5f,
				Rotation.FromAxis( forearm.Normal, halfAngle ) * swing * twist.Rotation );
		}
		var finalHand = new Transform( shoulder + axis * distance, endRotation, hand.Scale );
		var finalUpper = new Transform( shoulder, upperRotation, upper.Scale );
		var finalLower = new Transform( shoulder + elbow, swing * lower.Rotation, lower.Scale );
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
