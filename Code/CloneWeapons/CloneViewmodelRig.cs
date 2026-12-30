using System;

namespace Roleplay;

/// <summary>Camera-space weapon mount. Local to the owning client and independent of Human bones.</summary>
public sealed class CloneViewmodelRig : Component
{
	ModelRenderer main, second;
	CloneWeaponCatalog.Entry item;
	float lowered, ads, phase, stride, kick, reload, equip;
	Angles previous, sway;
	bool visible;
	internal ModelRenderer Weapon => main;
	internal ModelRenderer Offhand => second;

	public void Present( CameraComponent camera, CloneWeapon id, bool aiming, float speed, bool safe = false )
	{
		if ( item.Id != id )
		{
			if ( main.IsValid() ) main.GameObject.Destroy();
			if ( second.IsValid() ) second.GameObject.Destroy();
			main = second = null;
			item = CloneWeaponCatalog.Get( id );
			visible = false;
			if ( item.Id == CloneWeapon.None ) return;
			main = CloneWeaponRig.Prop( GameObject, "View weapon R", Model.Load( item.Path ) );
			if ( item.Dual ) second = CloneWeaponRig.Prop( GameObject, "View weapon L", main.Model );
		}
		if ( !main.IsValid() ) return;
		var view = camera.WorldTransform;
		var angles = view.Rotation.Angles();
		if ( !visible )
		{
			equip = 1;
			ads = stride = 0;
			previous = angles;
			sway = default;
			visible = true;
		}

		float dt = Time.Delta;
		float smooth = 1 - MathF.Exp( -14 * dt );
		ads += ((aiming ? 1 : 0) - ads) * smooth;
		stride += (Math.Clamp( speed / 180, 0, 1 ) - stride) * smooth;
		phase = (phase + dt * (7 + 5 * stride)) % (2 * MathF.PI);
		var delta = (angles - previous).Normal;
		previous = angles;
		float rate = .012f / MathF.Max( dt, .001f );
		sway.pitch += (Math.Clamp( -delta.pitch * rate, -4, 4 ) - sway.pitch) * smooth;
		sway.yaw += (Math.Clamp( -delta.yaw * rate, -5, 5 ) - sway.yaw) * smooth;
		float dip = MathF.Sin( reload * MathF.PI ) + equip;
		float amplitude = stride * (1 - .8f * ads);
		var bob = new Vector3( -2 * kick, .7f * MathF.Sin( phase ) * amplitude,
			.42f * MathF.Cos( phase * 2 ) * amplitude - dip * 6 );
		lowered += ((safe && !aiming ? 1f : 0f) - lowered) * Math.Min( 1, Time.Delta * 10 );
		var rotation = (sway * (1 - ads * .7f) + new Angles( lowered * 18 + dip * 22 - kick * 6, 0, dip * 18 )).ToRotation();
		void Place( ModelRenderer prop, float side )
		{
			var from = new Vector3( 13, side * 6, -8 );
			var to = new Vector3( 10, item.Dual ? side * 3 : 0, -item.SightHeight );
			var anchor = new Transform( Vector3.Lerp( from, to, ads ) + bob, rotation );
			prop.WorldTransform = view.ToWorld( item.Mount( prop.Model, anchor ) );
			prop.Enabled = true;
			prop.RenderType = ModelRenderer.ShadowRenderType.Off;
			// This project's single CameraComponent draws the default layer.
			// Keep it enabled even when a viewmodel pass is unavailable.
			if ( prop.SceneObject is { } visual ) visual.Flags.ViewModelLayer = true;
		}
		Place( main, -1 );
		if ( second.IsValid() ) Place( second, 1 );
		kick *= MathF.Exp( -18 * dt );
		equip = Math.Max( 0, equip - dt * 4 );
		reload = Math.Max( 0, reload - dt / (item.Hold == CloneHold.HeavyHip ? 4.6f : 1.5f) );
	}

	public void Fire() => kick = 1;
	public void Reload() => reload = 1;

	public void Hide()
	{
		if ( main.IsValid() ) main.Enabled = false;
		if ( second.IsValid() ) second.Enabled = false;
		kick = reload = 0;
		visible = false;
	}
}
