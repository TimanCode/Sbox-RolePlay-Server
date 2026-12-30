using System;
using System.Collections.Generic;

namespace Roleplay;

/// <summary>
/// Full Battlefront II (2017) blaster visual effect:
/// - Official BF2 muzzle starburst + directional plasma jet + barrel smoke wisp + muzzle PointLight
/// - Layered HDR blaster bolt with official BF2 feathered core + traveling dynamic PointLight (casts moving reflections)
/// - Official BF2 surface impact shockwave ring + electric lightning arcs + ballistic sparks + smoke puff + flash PointLight
/// - Persistent PBR normal-mapped BF2 scorch crater Decal with glossy melted rim &amp; cooling molten ember glow
/// </summary>
public sealed class PlasmaBolt : Component
{
	const string VfxRoot = "materials/vfx/bf2_blaster/";
	const int MaxScorchDecals = 40;

	static readonly Queue<GameObject> ActiveScorches = new();

	static Texture TexScorchColor, TexScorchNormal, TexScorchRmo, TexScorchEmber;
	static Sprite SprMuzzleStar, SprMuzzleCone, SprBoltCore, SprImpactRing, SprSparkArc, SprSmoke, SprScorchEmber;

	Vector3 start, end, direction, hitNormal;
	float age, distance, speed, scale;
	bool hit, hitCharacter, impactSpawned, passbyPlayed;
	Color coreCol, glowCol, haloCol, lightCol;

	LineRenderer core, glow, halo;
	SpriteRenderer boltOrb, muzzleStar, muzzleConeA, muzzleConeB, muzzleSmoke;
	PointLight muzzleLight, travelLight, impactLight;
	SpriteRenderer impactRing, impactSmoke;
	SpriteRenderer[] sparkArcs;
	LineRenderer[] sparks;
	Vector3[] sparkDirs;

	static void EnsureTextures()
	{
		SprMuzzleStar ??= LoadSprite( "bf2_muzzle_star.png" );
		SprMuzzleCone ??= LoadSprite( "bf2_muzzle_cone.png" );
		SprBoltCore ??= LoadSprite( "bf2_bolt_core.png" );
		SprImpactRing ??= LoadSprite( "bf2_impact_ring.png" );
		SprSparkArc ??= LoadSprite( "bf2_impact_spark_arc.png" );
		SprSmoke ??= LoadSprite( "bf2_impact_smoke.png" );
		TexScorchColor ??= Texture.Load( VfxRoot + "bf2_scorch_color_rgba.png" );
		TexScorchNormal ??= Texture.Load( VfxRoot + "bf2_scorch_normal.png" );
		TexScorchRmo ??= Texture.Load( VfxRoot + "bf2_scorch_rmo.png" );
		TexScorchEmber ??= Texture.Load( VfxRoot + "bf2_scorch_ember.png" );
		if ( SprScorchEmber == null && TexScorchEmber != null )
			SprScorchEmber = Sprite.FromTexture( TexScorchEmber );
	}

	static Sprite LoadSprite( string fileName )
	{
		var tex = Texture.Load( VfxRoot + fileName );
		return tex != null ? Sprite.FromTexture( tex ) : null;
	}

	static List<Vector3> BoltPoints( Vector3 tail, Vector3 head ) =>
	[
		tail,
		Vector3.Lerp( tail, head, 0.22f ),
		Vector3.Lerp( tail, head, 0.58f ),
		Vector3.Lerp( tail, head, 0.86f ),
		head
	];

	public static void Fire( Vector3 from, Vector3 to, bool contact ) =>
		Fire( from, to, contact, Vector3.Zero, CloneWeapon.DC15S, false );

	public static void Fire( Vector3 from, Vector3 to, bool contact, Vector3 normal, CloneWeapon weapon, bool struckCharacter = false )
	{
		if ( Application.IsDedicatedServer ) return;
		var go = new GameObject( true, "BF2_BlasterBolt" );
		go.NetworkMode = NetworkMode.Never;
		go.Components.Create<PlasmaBolt>().Launch( from, to, contact, normal, weapon, struckCharacter );
	}

	void Launch( Vector3 from, Vector3 to, bool contact, Vector3 normal, CloneWeapon weapon, bool struckCharacter )
	{
		EnsureTextures();
		start = from;
		end = to;
		hit = contact;
		hitCharacter = struckCharacter;
		distance = from.Distance( to );
		direction = distance > 0.01f ? (to - from).Normal : Vector3.Forward;
		hitNormal = normal.LengthSquared > 0.01f ? normal.Normal : -direction;

		bool heavy = weapon is CloneWeapon.RPS6 or CloneWeapon.Z6 or CloneWeapon.DC15A or CloneWeapon.DC15X;
		scale = weapon switch
		{
			CloneWeapon.RPS6 => 2.4f,
			CloneWeapon.Z6 => 1.28f,
			CloneWeapon.DC15X => 1.38f,
			CloneWeapon.DC15A => 1.18f,
			CloneWeapon.DC17 or CloneWeapon.DualDC17 => 0.82f,
			_ => 1.0f
		};
		speed = weapon == CloneWeapon.DC15X ? Math.Max( 6800f, distance / 0.25f ) : Math.Max( 4600f, distance / 0.38f );

		// Authentic Clone Wars Republic electric cyan-blue plasma palette (HDR for crisp bloom & reflections)
		coreCol = new Color( 2.8f, 4.8f, 6.8f, 1.0f );
		glowCol = new Color( 0.10f, 0.76f, 3.2f, 0.85f );
		haloCol = new Color( 0.04f, 0.42f, 1.9f, 0.16f );
		lightCol = new Color( 0.22f, 0.74f, 1.0f ) * (heavy ? 4.4f : 3.6f);

		// 1. Sleek tapered 3-layer HDR blaster bolt ribbon (slender BF2 silhouette, zero boxy edges)
		core = MakeBeam( 0.46f * scale, coreCol );
		glow = MakeBeam( 1.28f * scale, glowCol );
		halo = MakeBeam( 2.75f * scale, haloCol );

		// Leading optical BF2 plasma orb
		boltOrb = MakeSprite( "BoltOrb", SprBoltCore, new Vector2( 13f, 13f ) * scale, new Color( 1.4f, 2.8f, 4.8f, 0.95f ), true, true );
		boltOrb.WorldPosition = start;

		// 2. Official BF2 Muzzle Flash: optical 8-ray starburst + crossed 3D directional cones + barrel smoke
		var refUp = Math.Abs( direction.z ) > 0.92f ? Vector3.Forward : Vector3.Up;
		var sideA = Vector3.Cross( direction, refUp ).Normal;
		var sideB = Vector3.Cross( direction, sideA ).Normal;
		float randRoll = Game.Random.Float( 0f, 360f );
		var coneSpin = Rotation.FromAxis( direction, randRoll );
		var coneA = coneSpin * sideA;
		var coneB = coneSpin * sideB;

		muzzleStar = MakeSprite( "MuzzleStar", SprMuzzleStar, new Vector2( 26f, 26f ) * scale, new Color( 1.6f, 3.4f, 5.6f, 1.0f ), true, true );
		muzzleStar.WorldPosition = start + direction * 2.5f;
		muzzleStar.WorldRotation = Rotation.FromRoll( randRoll );

		muzzleConeA = MakeSprite( "MuzzleConeA", SprMuzzleCone, new Vector2( 13f, 26f ) * scale, new Color( 0.75f, 2.3f, 4.6f, 0.95f ), true, false );
		muzzleConeA.WorldPosition = start + direction * (12f * scale);
		muzzleConeA.WorldRotation = Rotation.LookAt( coneA, direction );

		muzzleConeB = MakeSprite( "MuzzleConeB", SprMuzzleCone, new Vector2( 13f, 26f ) * scale, new Color( 0.75f, 2.3f, 4.6f, 0.95f ), true, false );
		muzzleConeB.WorldPosition = start + direction * (12f * scale);
		muzzleConeB.WorldRotation = Rotation.LookAt( coneB, direction );

		muzzleSmoke = MakeSprite( "MuzzleSmoke", SprSmoke, new Vector2( 9f, 9f ) * scale, new Color( 0.68f, 0.78f, 0.90f, 0.24f ), false, true );
		muzzleSmoke.WorldPosition = start + direction * 5f;

		// 3. Dynamic Lighting & Specular Reflections (Muzzle burst + Traveling Bolt light!)
		muzzleLight = MakeLight( "MuzzleLight", start + direction * 4f, lightCol * 1.15f, (heavy ? 215f : 180f) * scale );
		travelLight = MakeLight( "BoltLight", start, lightCol * 0.95f, 155f * scale );

		Draw();
	}

	PointLight MakeLight( string name, Vector3 pos, Color color, float radius )
	{
		var go = new GameObject( GameObject, true, name );
		go.NetworkMode = NetworkMode.Never;
		go.WorldPosition = pos;
		var l = go.Components.Create<PointLight>();
		l.Shadows = false;
		l.LightColor = color;
		l.Radius = radius;
		l.Attenuation = 1.65f;
		return l;
	}

	SpriteRenderer MakeSprite( string name, Sprite spr, Vector2 size, Color color, bool additive, bool billboard )
	{
		var go = new GameObject( GameObject, true, name );
		go.NetworkMode = NetworkMode.Never;
		var sr = go.Components.Create<SpriteRenderer>();
		sr.Sprite = spr;
		sr.Size = size;
		sr.Color = color;
		sr.Additive = additive;
		sr.Opaque = false;
		sr.Shadows = false;
		sr.Lighting = !additive;
		sr.DepthFeather = 0f;
		sr.Billboard = billboard ? SpriteRenderer.BillboardMode.Always : SpriteRenderer.BillboardMode.None;
		return sr;
	}

	LineRenderer MakeBeam( float width, Color color )
	{
		var go = new GameObject( GameObject, true, "PlasmaBeam" );
		go.NetworkMode = NetworkMode.Never;
		var line = go.Components.Create<LineRenderer>();
		line.UseVectorPoints = true;
		line.VectorPoints = BoltPoints( start, end );
		line.Opaque = false;
		line.Additive = true;
		line.Lighting = line.CastShadows = false;
		line.StartCap = SceneLineObject.CapStyle.Rounded;
		line.EndCap = SceneLineObject.CapStyle.Rounded;
		line.SplineInterpolation = 4;
		line.Width = new Curve(
			new Curve.Frame( 0.0f, width * 0.10f ),
			new Curve.Frame( 0.25f, width * 0.78f ),
			new Curve.Frame( 0.78f, width * 1.00f ),
			new Curve.Frame( 0.94f, width * 0.65f ),
			new Curve.Frame( 1.0f, width * 0.16f )
		);
		line.Color = new Gradient(
			new Gradient.ColorFrame( 0.0f, color.WithAlpha( 0.0f ) ),
			new Gradient.ColorFrame( 0.24f, color ),
			new Gradient.ColorFrame( 0.88f, color ),
			new Gradient.ColorFrame( 1.0f, color.WithAlpha( 0.20f ) )
		);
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
		float impactAge = (travel - distance) / speed;
		float maxLifetime = hit ? 0.62f : 0.24f;
		if ( impactAge > maxLifetime )
		{
			GameObject.Destroy();
			return;
		}

		// --- 1. Muzzle Flash & Barrel Smoke ---
		float mT = Math.Clamp( age / 0.068f, 0f, 1f );
		bool mAlive = mT < 1f;
		muzzleStar.Enabled = muzzleConeA.Enabled = muzzleConeB.Enabled = mAlive;
		if ( mAlive )
		{
			float inv = 1f - mT;
			float pop = inv * inv;
			muzzleStar.Size = new Vector2( 20f + 12f * mT, 20f + 12f * mT ) * scale;
			muzzleStar.Color = new Color( 1.5f * pop, 3.2f * pop, 5.2f * pop, pop );
			muzzleConeA.Size = muzzleConeB.Size = new Vector2( 10f * (1f - 0.3f * mT), 20f + 12f * mT ) * scale;
			muzzleConeA.Color = muzzleConeB.Color = new Color( 0.65f * pop, 2.1f * pop, 4.2f * pop, pop );
		}
		float mlT = Math.Clamp( age / 0.095f, 0f, 1f );
		muzzleLight.Enabled = mlT < 1f;
		if ( muzzleLight.Enabled )
			muzzleLight.Radius = (180f * scale) * (1f - mlT) * (1f - mlT);

		float msT = Math.Clamp( age / 0.32f, 0f, 1f );
		muzzleSmoke.Enabled = msT < 1f;
		if ( muzzleSmoke.Enabled )
		{
			muzzleSmoke.WorldPosition = start + direction * (6f + msT * 12f) + Vector3.Up * (msT * 16f);
			muzzleSmoke.Size = new Vector2( 7f + msT * 16f, 7f + msT * 16f ) * scale;
			muzzleSmoke.Color = new Color( 0.70f, 0.80f, 0.92f, 0.22f * (1f - msT) * (1f - msT) );
		}

		// --- 2. Traveling Bolt + Moving Dynamic Reflection Light ---
		bool inFlight = distance > 0.1f && impactAge < 0f;
		core.Enabled = glow.Enabled = halo.Enabled = boltOrb.Enabled = travelLight.Enabled = inFlight;
		if ( inFlight )
		{
			float boltLen = 62f * scale;
			var tail = start + direction * Math.Max( 0f, travel - boltLen );
			var head = start + direction * Math.Min( distance, travel + 14f );
			var pts = BoltPoints( tail, head );
			core.VectorPoints = glow.VectorPoints = halo.VectorPoints = pts;
			boltOrb.WorldPosition = head;
			travelLight.WorldPosition = Vector3.Lerp( tail, head, 0.75f );
			CheckPassby( head );
		}

		// --- 3. Surface Impact Burst (BF2 Ring + Electric Arcs + Sparks + Smoke + PBR Scorch Decal + Light!) ---
		if ( !hit || impactAge < 0f ) return;
		if ( !impactSpawned )
		{
			impactSpawned = true;
			SpawnImpact();
		}

		// Impact Flash PointLight (illuminates struck wall/floor + normal-mapped scorch rim!)
		float ilT = Math.Clamp( impactAge / 0.14f, 0f, 1f );
		impactLight.Enabled = ilT < 1f;
		if ( impactLight.Enabled )
		{
			float f = (1f - ilT) * (1f - ilT);
			impactLight.Radius = (235f * scale) * f;
			impactLight.LightColor = Color.Lerp( new Color( 1.2f, 0.72f, 0.35f ), lightCol * 1.4f, f ) * (2.6f * f);
		}

		// Expanding BF2 Plasma Shockwave Ring
		float rT = Math.Clamp( impactAge / 0.135f, 0f, 1f );
		impactRing.Enabled = rT < 1f;
		if ( impactRing.Enabled )
		{
			float ease = 1f - (1f - rT) * (1f - rT);
			float sz = (4f + 24f * ease) * scale;
			impactRing.Size = new Vector2( sz, sz );
			float a = (1f - rT) * (1f - rT);
			impactRing.Color = new Color( 0.8f * a, 2.2f * a, 4.2f * a, a );
		}

		// Jagged BF2 Electric Plasma Arcs
		float aT = Math.Clamp( impactAge / 0.095f, 0f, 1f );
		for ( int i = 0; i < sparkArcs.Length; i++ )
		{
			sparkArcs[i].Enabled = aT < 1f;
			if ( aT < 1f )
			{
				float f = 1f - aT;
				sparkArcs[i].Size = new Vector2( 5.5f * scale, (14f + 16f * aT) * scale );
				sparkArcs[i].Color = new Color( 0.9f * f, 2.4f * f, 4.8f * f, f );
			}
		}

		// Ballistic Hot Plasma Sparks spraying off surface hemisphere
		float sT = Math.Clamp( impactAge / 0.24f, 0f, 1f );
		for ( int i = 0; i < sparks.Length; i++ )
		{
			sparks[i].Enabled = sT < 1f;
			if ( sT >= 1f ) continue;
			var vel = sparkDirs[i];
			float t = impactAge + 0.008f;
			var tip = end + hitNormal * 1.5f + vel * t + Vector3.Down * (420f * t * t);
			var tailPt = tip - (vel + Vector3.Down * (840f * t)) * Math.Max( 0.005f, 0.032f * (1f - sT) );
			sparks[i].VectorPoints = [tailPt, Vector3.Lerp( tailPt, tip, 0.55f ), tip];
		}

		// Rising BF2 Impact Smoke Puff
		float smT = Math.Clamp( impactAge / 0.60f, 0f, 1f );
		impactSmoke.Enabled = smT < 1f;
		if ( impactSmoke.Enabled )
		{
			impactSmoke.WorldPosition = end + hitNormal * (4f + smT * 18f) + Vector3.Up * (smT * 24f);
			float sSz = (10f + smT * 28f) * scale;
			impactSmoke.Size = new Vector2( sSz, sSz );
			impactSmoke.Color = new Color( 0.45f, 0.49f, 0.54f, 0.36f * (1f - smT) * (1f - smT) );
		}
	}

	void SpawnImpact()
	{
		var impactPos = end + hitNormal * 1.8f;
		var surfRot = Rotation.LookAt( hitNormal, Math.Abs( hitNormal.z ) > 0.92f ? Vector3.Forward : Vector3.Up );

		impactLight = MakeLight( "ImpactLight", end + hitNormal * 8f, lightCol * 1.5f, 235f * scale );

		// Expanding BF2 plasma shockwave ring aligned flat on struck surface (+X = hitNormal)
		impactRing = MakeSprite( "ImpactRing", SprImpactRing, new Vector2( 8f, 8f ) * scale, new Color( 0.9f, 2.5f, 4.6f, 1f ), true, false );
		impactRing.WorldPosition = impactPos;
		impactRing.WorldRotation = surfRot * Rotation.FromRoll( Game.Random.Float( 0f, 360f ) );

		// 3 radial jagged BF2 electric arcs
		sparkArcs = new SpriteRenderer[3];
		for ( int i = 0; i < sparkArcs.Length; i++ )
		{
			float ang = i * 120f + Game.Random.Float( -25f, 25f );
			var dir = (surfRot * Rotation.FromRoll( ang ) * Vector3.Up * 0.78f + hitNormal * 0.62f).Normal;
			var arc = MakeSprite( $"SparkArc_{i}", SprSparkArc, new Vector2( 6.5f, 16f ) * scale, new Color( 0.9f, 2.4f, 4.8f, 1f ), true, true );
			arc.WorldPosition = end + dir * (7.5f * scale);
			sparkArcs[i] = arc;
		}

		// 10 ballistic sparks with cyan-hot -> molten-orange cooling tint
		sparks = new LineRenderer[10];
		sparkDirs = new Vector3[10];
		for ( int i = 0; i < sparks.Length; i++ )
		{
			bool cyanSpark = i % 2 == 0;
			var col = cyanSpark ? new Color( 0.85f, 2.4f, 5.2f ) : new Color( 3.6f, 1.55f, 0.35f );
			sparks[i] = MakeBeam( (cyanSpark ? 0.68f : 0.56f) * scale, col );
			float roll = i * 36f + Game.Random.Float( -14f, 14f );
			var radial = surfRot * Rotation.FromRoll( roll ) * Vector3.Up;
			sparkDirs[i] = radial * Game.Random.Float( 65f, 175f ) + hitNormal * Game.Random.Float( 45f, 130f );
		}

		// Rising impact smoke puff
		impactSmoke = MakeSprite( "ImpactSmoke", SprSmoke, new Vector2( 11f, 11f ) * scale, new Color( 0.45f, 0.49f, 0.54f, 0.36f ), false, true );
		impactSmoke.WorldPosition = end + hitNormal * 4f;

		// Persistent PBR Normal-Mapped BF2 Blaster Scorch Crater Decal (world geometry only!)
		if ( !hitCharacter && TexScorchColor != null )
			SpawnScorchDecal( end, hitNormal, scale );
	}

	static void SpawnScorchDecal( Vector3 pos, Vector3 normal, float sc )
	{
		while ( ActiveScorches.Count >= MaxScorchDecals )
		{
			var oldest = ActiveScorches.Dequeue();
			if ( oldest.IsValid() ) oldest.Destroy();
		}

		var go = new GameObject( true, "BF2_BlasterScorch" );
		go.NetworkMode = NetworkMode.Never;
		go.WorldPosition = pos + normal * 0.5f;
		// Decal projects along +Forward -> face into the surface (-normal)
		go.WorldRotation = Rotation.LookAt( -normal, Math.Abs( normal.z ) > 0.92f ? Vector3.Forward : Vector3.Up )
			* Rotation.FromRoll( Game.Random.Float( 0f, 360f ) );

		var scorch = go.Components.Create<BlasterScorchDecal>();
		scorch.Init( sc, TexScorchColor, TexScorchNormal, TexScorchRmo, TexScorchEmber, SprScorchEmber );
		ActiveScorches.Enqueue( go );
	}

	void CheckPassby( Vector3 boltPos )
	{
		if ( passbyPlayed || distance < 260f ) return;
		var cam = Scene?.Camera;
		if ( !cam.IsValid() ) return;
		var camPos = cam.WorldPosition;
		if ( camPos.Distance( start ) < 160f ) return;
		if ( camPos.Distance( boltPos ) < 155f )
		{
			passbyPlayed = true;
			CloneAudio.PlayPassby( boltPos, scale >= 1.15f );
		}
	}
}

/// <summary>
/// Persistent PBR BF2 blaster scorch crater with normal-mapped glossy melted rim
/// and glowing molten ember core that cools smoothly before fading out.
/// </summary>
internal sealed class BlasterScorchDecal : Component
{
	Decal decal;
	SpriteRenderer ember;
	float age;
	const float EmberCoolSeconds = 2.4f;
	const float TotalLifeSeconds = 16.0f;

	internal void Init( float scale, Texture col, Texture norm, Texture rmo, Texture emberTex, Sprite emberSpr )
	{
		float sz = Game.Random.Float( 7.5f, 10.5f ) * scale;
		decal = GameObject.Components.Create<Decal>();
		decal.Size = new Vector2( sz, sz );
		decal.Depth = 8f;
		decal.Transient = true;
		decal.ColorTint = Color.White;
		decal.ColorMix = 1.0f;
		decal.AttenuationAngle = 0.85f;
		decal.Decals =
		[
			new DecalDefinition
			{
				ColorTexture = col,
				NormalTexture = norm,
				RoughMetalOcclusionTexture = rmo,
				EmissiveTexture = emberTex,
				EmissionEnergy = 1.45f,
				CoverageAmount = 1.0f,
				Tint = Color.White,
				ColorMix = 1.0f,
				Width = 1f,
				Height = 1f
			}
		];

		// Subtle additive molten ember sprite flush on surface (+X facing outward from wall) that cools over 2.4s
		if ( emberSpr != null )
		{
			var ego = new GameObject( GameObject, true, "ScorchEmber" );
			ego.NetworkMode = NetworkMode.Never;
			ego.LocalPosition = Vector3.Backward * 0.45f;
			ego.LocalRotation = Rotation.FromYaw( 180f );
			ember = ego.Components.Create<SpriteRenderer>();
			ember.Sprite = emberSpr;
			ember.Size = new Vector2( sz * 0.44f, sz * 0.44f );
			ember.Color = new Color( 1.75f, 0.58f, 0.14f, 0.80f );
			ember.Additive = true;
			ember.Opaque = false;
			ember.Shadows = false;
			ember.Lighting = false;
			ember.Billboard = SpriteRenderer.BillboardMode.None;
		}
	}

	protected override void OnUpdate()
	{
		age += Time.Delta;
		if ( age >= TotalLifeSeconds )
		{
			GameObject.Destroy();
			return;
		}
		if ( ember.IsValid() )
		{
			float eT = Math.Clamp( age / EmberCoolSeconds, 0f, 1f );
			ember.Enabled = eT < 1f;
			if ( ember.Enabled )
			{
				float cool = (1f - eT) * (1f - eT);
				ember.Color = new Color( 1.75f * cool, 0.58f * cool * cool, 0.14f * cool * cool, 0.85f * cool );
			}
		}
		if ( decal.IsValid() && age > TotalLifeSeconds - 2.5f )
		{
			float fade = Math.Clamp( (TotalLifeSeconds - age) / 2.5f, 0f, 1f );
			decal.ColorTint = Color.White.WithAlpha( fade );
		}
	}
}
