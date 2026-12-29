using System;

namespace Roleplay;

public sealed class PlasmaBolt : Component
{
	Vector3 start, end, direction;
	float age, distance, speed;
	bool hit;
	LineRenderer core, glow, halo;
	PointLight flash;
	LineRenderer[] sparks;

	internal static void Fire( Vector3 from, Vector3 to, bool contact )
	{
		var go = new GameObject( true, "Plasma" );
		go.NetworkMode = NetworkMode.Never;
		go.Components.Create<PlasmaBolt>().Launch( from, to, contact );
	}

	void Launch( Vector3 from, Vector3 to, bool contact )
	{
		start = from;
		end = to;
		hit = contact;
		distance = from.Distance( to );
		direction = distance > .01f ? (to - from).Normal : Vector3.Up;
		speed = Math.Max( 4200, distance / .4f );
		core = Beam( .55f, new Color( 1.6f, 3, 5 ) );
		glow = Beam( 1.3f, new Color( .05f, .52f, 2 ) );
		halo = Beam( 3.2f, new Color( .04f, .42f, 1, .24f ) );
		var light = new GameObject( GameObject, true, "Flash" );
		light.NetworkMode = NetworkMode.Never;
		flash = light.Components.Create<PointLight>();
		flash.Shadows = false;
		flash.LightColor = new Color( .12f, .55f, 1 ) * 3;
		Draw();
	}

	LineRenderer Beam( float width, Color color )
	{
		var go = new GameObject( GameObject, true, "Plasma beam" );
		go.NetworkMode = NetworkMode.Never;
		var line = go.Components.Create<LineRenderer>();
		line.UseVectorPoints = true;
		line.VectorPoints = [start, end];
		line.Opaque = false;
		line.Additive = true;
		line.Lighting = line.CastShadows = false;
		line.Width = new Curve( new Curve.Frame( 0, width * .15f ), new Curve.Frame( .75f, width ), new Curve.Frame( 1, width * .45f ) );
		line.Color = new Gradient( new Gradient.ColorFrame( 0, color.WithAlpha( .1f ) ), new Gradient.ColorFrame( .75f, color ), new Gradient.ColorFrame( 1, color ) );
		return line;
	}

	protected override void OnUpdate()
	{
		age += Time.Delta;
		Draw();
	}

	void Draw()
	{
		float travel = age * speed;
		float impact = (travel - distance) / speed;
		if ( impact > (hit ? .105f : 0) )
		{
			GameObject.Destroy();
			return;
		}
		var tail = start + direction * Math.Max( 0, travel - 42 );
		var head = start + direction * Math.Min( distance, travel + 12 );
		core.Enabled = glow.Enabled = halo.Enabled = distance > .1f && impact < 0;
		if ( core.Enabled )
		{
			core.VectorPoints = glow.VectorPoints = halo.VectorPoints = [tail, head];
		}
		bool burst = hit && impact >= 0;
		flash.WorldPosition = burst ? end - direction * 2 : start;
		flash.Radius = Math.Max( 0, burst ? 50 - impact * 650 : 34 - age * 800 );
		if ( !burst ) return;
		sparks ??= new LineRenderer[6];
		for ( int i = 0; i < sparks.Length; i++ )
		{
			var spark = sparks[i] ??= Beam( .65f, new Color( .55f, 1.6f, 3 ) );
			var radial = Rotation.LookAt( direction ) * Rotation.FromRoll( i * 60 + 15 ) * Vector3.Up;
			var velocity = radial * (85 + i * 12) - direction * (40 + i * 9);
			var tip = end + velocity * (impact + .015f) + Vector3.Down * (350 * impact * impact);
			spark.VectorPoints = [tip - velocity * (.03f - impact * .28f), tip];
		}
	}
}
