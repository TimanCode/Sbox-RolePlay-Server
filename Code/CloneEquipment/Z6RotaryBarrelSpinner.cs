using System;

namespace CloneWars.Equipment;

/// <summary>
/// Drives smooth spin-up / spin-down rotation of the Z-6 Rotary Blaster Cannon's
/// 6-barrel cluster and copper accelerator core around local +X (roll axis).
/// Works both in the s&amp;box Editor viewport and at runtime.
/// </summary>
[Title( "Z-6 Rotary Barrel Spinner" )]
[Category( "CloneWars/Weapons" )]
[Icon( "autorenew" )]
public sealed class Z6RotaryBarrelSpinner : Component, Component.ExecuteInEditor
{
	/// <summary>
	/// Child GameObject holding the z6_rotary_barrels.vmdl mesh.
	/// If left unassigned, auto-discovers a child named "BarrelRotor" or using z6_rotary_barrels.
	/// </summary>
	[Property]
	public GameObject BarrelRotor { get; set; }

	/// <summary>
	/// Whether the rotary barrel cluster is currently revving / firing.
	/// </summary>
	[Property]
	public bool IsSpinning { get; set; } = true;

	/// <summary>
	/// Animate barrel rotation inside the s&amp;box Editor scene view as well as Play mode.
	/// </summary>
	[Property]
	public bool SpinInEditor { get; set; } = true;

	/// <summary>
	/// Maximum angular speed in degrees per second around the barrel axis (+X).
	/// </summary>
	[Property, Range( 60f, 1800f )]
	public float MaxSpinSpeed { get; set; } = 540f;

	/// <summary>
	/// Seconds to accelerate from rest to MaxSpinSpeed.
	/// </summary>
	[Property, Range( 0.05f, 3.0f )]
	public float SpinUpTime { get; set; } = 0.65f;

	/// <summary>
	/// Seconds to coast down from MaxSpinSpeed to rest.
	/// </summary>
	[Property, Range( 0.1f, 4.0f )]
	public float SpinDownTime { get; set; } = 1.15f;

	/// <summary>
	/// Current normalized spin speed [0..1] (useful for firing gate &amp; motor audio pitch).
	/// </summary>
	public float SpinNormalized => MaxSpinSpeed > 1f ? Math.Clamp( _currentSpeed / MaxSpinSpeed, 0f, 1f ) : 0f;

	/// <summary>
	/// Local spin axis of the barrel cluster in s&amp;box model space.
	/// Wavefront .obj (+X forward) maps to s&amp;box -Y (Vector3.Right = 0, -1, 0).
	/// </summary>
	[Property]
	public Vector3 LocalSpinAxis { get; set; } = Vector3.Right;

	private float _currentSpeed;
	private float _rollAngle;

	public void SetFiring( bool active )
	{
		IsSpinning = active;
	}

	protected override void OnEnabled()
	{
		ResolveRotor();
	}

	protected override void OnUpdate()
	{
		if ( Scene.IsEditor && !SpinInEditor )
			return;

		if ( !BarrelRotor.IsValid() )
		{
			ResolveRotor();
			if ( !BarrelRotor.IsValid() )
				return;
		}

		float dt = Math.Clamp( Time.Delta, 0f, 0.05f );
		float target = IsSpinning ? MaxSpinSpeed : 0f;
		float rate = IsSpinning
			? MaxSpinSpeed / Math.Max( SpinUpTime, 0.05f )
			: MaxSpinSpeed / Math.Max( SpinDownTime, 0.05f );

		if ( _currentSpeed < target )
			_currentSpeed = Math.Min( target, _currentSpeed + rate * dt );
		else if ( _currentSpeed > target )
			_currentSpeed = Math.Max( target, _currentSpeed - rate * dt );

		if ( _currentSpeed > 0.01f )
		{
			_rollAngle = (_rollAngle + _currentSpeed * dt) % 360f;
			var axis = LocalSpinAxis.LengthSquared > 1e-4f ? LocalSpinAxis.Normal : Vector3.Right;
			BarrelRotor.LocalRotation = Rotation.FromAxis( axis, _rollAngle );
		}
	}

	private void ResolveRotor()
	{
		if ( BarrelRotor.IsValid() )
			return;

		foreach ( var child in GameObject.Children )
		{
			if ( !child.IsValid() )
				continue;

			if ( string.Equals( child.Name, "BarrelRotor", StringComparison.OrdinalIgnoreCase ) )
			{
				BarrelRotor = child;
				return;
			}

			var mr = child.Components.Get<ModelRenderer>();
			if ( mr.IsValid() && mr.Model is not null &&
			     (mr.Model.Name?.Contains( "z6_rotary_barrels", StringComparison.OrdinalIgnoreCase ) ?? false) )
			{
				BarrelRotor = child;
				return;
			}
		}
	}
}
