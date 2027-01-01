using System;
using System.Collections.Generic;
using System.Linq;
using Roleplay.Units;

namespace Roleplay;

public sealed partial class CharacterLab
{
	internal readonly Dictionary<Guid, int> Charges = new();
	internal Bag Loadout( Guid id ) => stock.Current.Read( id );

	Units.Snapshot PreviewLoadout()
	{
		if ( !SampleStock ) return null;
		var data = new InventoryData();
		var start = WorldPosition + new Vector3( -224, -224, 0 );
		int row = 0;
		foreach ( var entry in CloneWeaponCatalog.All )
		{
			if ( CloneWeaponCatalog.FindGun( entry.Id ) is not { } gun ) continue;
			float y = (row++ - 4) * 18;
			PlaceSample( gun.Key, 1, start + new Vector3( 58, y, 0 ) );
			PlaceSample( Items.Types[gun.Key].AmmoKey, 4, start + new Vector3( 23, y, 0 ) );
		}
		string[] gear =
		[
			"coruscant_guard_helmet", "coruscant_guard_chest", "coruscant_guard_legs",
			"belt_pouches_neutral", "arc_kama_neutral", "dc17_holster_rig",
			"commander_visor_neutral", "clone_blast_visor", "macrobinoculars",
			"rangefinder_antenna", "shoulder_antenna", "rank_plaque",
			"officer_pauldron_neutral", "commander_pauldron_neutral", "arc_pauldron",
			"chest_ammo_rig", "airborne_bandolier"
		];
		for ( int i = 0; i < gear.Length; i++ )
			PlaceSample( gear[i], 1, start + new Vector3( 104 + i / 6 * 32, (i % 6 - 2.5f) * 28, 0 ) );

		return new Units.Snapshot { Schema = 1, Data = new() { Inventory = Json.Serialize( data ) } };

		void PlaceSample( string key, int count, Vector3 point )
		{
			var floor = Scene.Trace.Ray( point + Vector3.Up * 80, point - Vector3.Up * 32 ).Run();
			if ( !floor.Hit || floor.Normal.z < .8f ) return;
			var p = floor.EndPosition;
			var item = new Item( Guid.NewGuid(), key, count, new( Pocket.Ground ) );
			data.Ground.Add( item.Id, new( item, new( p.x, p.y, p.z ) ) );
		}
	}

	internal bool ConsumeCell( CharacterMovement pawn, Item gun )
	{
		var id = pawn.CharacterId;
		try
		{
			units.ChangeBag( id, Loadout( id ).Revision, (_, bag) =>
			{
				var cell = bag.Visible().FirstOrDefault( i => i.Type == gun.Info().AmmoKey && i.Count > 0 );
				if ( cell == null || !bag.List.Any( i => i.Id == gun.Id && i.At == gun.At ) )
					throw new UnitError( "ItemNotFound" );
				bag.Remove( cell );
				if ( cell.Count > 1 ) bag.Receive( cell with { Count = cell.Count - 1 }, cell.At );
			} );
			ApplyBag( pawn, Loadout( id ) );
			return true;
		}
		catch ( UnitError error ) { Log.Warning( error.Message ); return false; }
	}
}

public sealed partial class CharacterMovement
{
	internal CharacterLab Armory;
	Guid equipped;
	int equippedIndex = -1;
	long inventoryRevision;
	float cooldown, spin, raised, loading;
	bool combatReady;
	[Sync( SyncFlags.FromHost )] public int Rounds { get; private set; }
	[Sync( SyncFlags.FromHost )] public int Cells { get; private set; }
	[Sync( SyncFlags.FromHost )] public bool Reloading { get; private set; }
	[Sync( SyncFlags.FromHost )] public bool SpinningHeavy { get; private set; }
	bool GunRaised => raised > 0;
	CloneWeaponCatalog.Gun gunSpec;
	bool HeavyGun => gunSpec?.Id == CloneWeapon.Z6;

	internal void SelectGun( int slot )
	{
		if ( CharacterLab.Authority ) HandleGun( Connection.Local, slot );
		else RequestGun( slot );
	}

	[Rpc.Host]
	void RequestGun( int slot ) => HandleGun( Rpc.Caller, slot );

	void HandleGun( Connection caller, int slot )
	{
		if ( !CharacterLab.Authority || caller == null || caller != peer || !Armory.IsValid() ||
			!CanUseWeapon || DatapadOpen || !simulation.Body.CanFight || slot < -1 || slot >= Items.QuickSlots ) return;
		var bag = Armory.Loadout( CharacterId );
		if ( slot == -1 )
		{
			if ( equipped != default && EquippedGun( bag ) != null ) BeginReload( GetComponent<CharacterPresentation>() );
			return;
		}
		var gun = bag.List.FirstOrDefault( i => i.QuickSlot() == slot );
		if ( CloneWeaponCatalog.FindGun( gun?.Type ) == null ) return;
		SetGun( gun.Id == equipped ? null : gun );
	}

	internal void ToggleWeaponSafe()
	{
		if ( CharacterLab.Authority ) HandleWeaponSafe( Connection.Local );
		else RequestWeaponSafe();
	}

	[Rpc.Host]
	void RequestWeaponSafe() => HandleWeaponSafe( Rpc.Caller );

	void HandleWeaponSafe( Connection caller )
	{
		if ( !CharacterLab.Authority || caller == null || caller != peer ||
			!CanUseWeapon || DatapadOpen || !simulation.Body.CanFight ) return;
		var visual = GetComponent<CharacterPresentation>();
		if ( !visual.IsValid() || visual.Weapon == CloneWeapon.None ) return;
		combatReady = !combatReady;
		visual.SetWeaponSafe( !combatReady && !GunRaised && Combat != Combat.Aiming && !Reloading );
	}

	internal void SetCombatReady( bool ready )
	{
		if ( CharacterLab.Authority ) combatReady = ready;
	}

	void SetGun( Item gun )
	{
		equipped = gun?.Id ?? default;
		gunSpec = CloneWeaponCatalog.FindGun( gun?.Type );
		spin = raised = loading = 0;
		combatReady = false;
		Reloading = false;
		SpinningHeavy = false;
		var visual = GetComponent<CharacterPresentation>();
		visual.Equip( gunSpec?.Id ?? CloneWeapon.None );
		visual.SetWeaponSafe( true );
		Rounds = Armory.Charges.GetValueOrDefault( equipped );
		Cells = gun == null ? 0 : Reserve( gun );
		if ( gun != null && Rounds == 0 ) BeginReload( visual );
	}

	int Reserve( Item gun )
	{
		var bag = Armory.Loadout( CharacterId );
		inventoryRevision = bag.Revision;
		string key = gun.Info().AmmoKey;
		return bag.Visible().Where( i => i.Type == key ).Sum( i => i.Count );
	}

	void BeginReload( CharacterPresentation visual )
	{
		if ( Reloading || Cells == 0 || Rounds >= gunSpec.Capacity ) return;
		loading = gunSpec.Reload;
		Reloading = true;
		spin = 0;
		visual.SetWeaponSafe( false );
		visual.GunAction( true );
	}

	Item EquippedGun( Bag inventory )
	{
		// Cache only the position. Always check the current item and slot after inventory changes.
		var items = inventory.List;
		if ( equippedIndex < 0 || equippedIndex >= items.Count || items[equippedIndex].Id != equipped )
			equippedIndex = items.FindIndex( i => i.Id == equipped );
		var gun = equippedIndex < 0 ? null : items[equippedIndex];
		return gun != null && gun.QuickSlot().HasValue ? gun : null;
	}

	void UpdateGun( bool allowed, float dt )
	{
		cooldown = Math.Max( 0, cooldown - dt );
		if ( equipped == default ) return;
		var inventory = Armory.Loadout( CharacterId );
		var gun = EquippedGun( inventory );
		if ( gun == null || !simulation.Body.Alive ) { SetGun( null ); return; }
		var visual = GetComponent<CharacterPresentation>();
		if ( inventory.Revision != inventoryRevision ) Cells = Reserve( gun );
		raised = Math.Max( 0, raised - dt );
		if ( !allowed )
		{
			Reloading = false;
			SpinningHeavy = false;
			spin = raised = 0;
			visual.SetWeaponSafe( true );
			return;
		}
		if ( Reloading )
		{
			SpinningHeavy = false;
			if ( (loading -= dt) > 0 ) return;
			Reloading = false;
			if ( Cells > 0 && Armory.ConsumeCell( this, gun ) )
			{
				Rounds = Armory.Charges[equipped] = gunSpec.Capacity;
				Cells--;
			}
		}
		bool heavySprint = HeavyGun && (Gait == Gait.Run || Velocity.WithZ( 0 ).Length >= 105f);
		bool trigger = (buttons & Trigger) != 0 && Rounds > 0 && !heavySprint;
		SpinningHeavy = HeavyGun && trigger;
		if ( heavySprint ) raised = 0;
		spin = trigger ? spin + dt : 0;
		if ( trigger ) raised = .45f;
		visual.SetWeaponSafe( !combatReady && !GunRaised && Combat != Combat.Aiming );
		if ( !trigger || cooldown > 0 || HeavyGun && spin < .4f ) return;
		cooldown = gunSpec.Interval;
		Armory.Charges[equipped] = --Rounds;
		visual.GunAction( false );
		var rotation = Aim.ToRotation();
		var forward = rotation.Forward;
		var eye = ShotOrigin;
		if ( cameraOffset.y > 0 )
		{
			// Find the point under the screen centre, then check the line of fire from the pawn.
			var desired = ShotOrigin - forward * cameraOffset.x + rotation.Right * cameraOffset.y;
			var camera = Scene.Trace.Sphere( 5, ShotOrigin, desired ).IgnoreGameObjectHierarchy( GameObject ).Run();
			eye = camera.StartedSolid ? ShotOrigin : camera.EndPosition;
		}
		var target = ShotEnd( eye, forward, out _, out _, out _ );
		// Headless hosts have no animated renderer. Keep the simulated barrel below eye level.
		bool left = gunSpec.Id == CloneWeapon.DualDC17 && Rounds % 2 == 0;
		var muzzle = visual.Muzzle( left ) ?? ShotOrigin + forward * (HeavyGun ? 35 : 30)
			+ rotation.Right * (left ? -6 : 6) + Vector3.Down * (HeavyGun ? 14 : 6);
		var reach = muzzle - ShotOrigin;
		var end = ShotEnd( ShotOrigin, reach.Normal, out var victim, out var hit, out var hitNormal, reach.Length );
		if ( hit ) muzzle = end;
		else
		{
			var delta = target - muzzle;
			end = ShotEnd( muzzle, delta.Dot( forward ) > 0 ? delta.Normal : forward, out victim, out hit, out hitNormal );
		}
		if ( gunSpec.Id == CloneWeapon.RPS6 )
		{
			if ( hit ) Blast( end, hitNormal, victim );
		}
		else if ( victim.IsValid() )
		{
			float height = (end.z - victim.WorldPosition.z) / victim.BodyHeight;
			var site = height > .82f ? Zone.Head : height < .42f ? Zone.Leg : Zone.Chest;
			victim.simulation?.Confirm( Guid.NewGuid(), LabAction.Hit, site, gunSpec.Damage * (site == Zone.Head ? 2 : 1) );
		}
		Tracer( muzzle, end, hit, hitNormal, victim.IsValid(), gunSpec.Id, left );
	}

	void Blast( Vector3 end, Vector3 normal, CharacterMovement direct )
	{
		const float radius = 180;
		var origin = end + normal * 2;
		foreach ( var other in Scene.GetAllComponents<CharacterMovement>() )
		{
			if ( other.Invisible || other.Life is Life.Dead or Life.Respawning ) continue;
			var center = other.WorldPosition + Vector3.Up * (other.BodyHeight * .5f);
			float distance = other == direct ? 0 : center.Distance( origin );
			if ( distance >= radius ) continue;
			if ( other != direct )
			{
				var wall = Scene.Trace.Ray( origin, center ).IgnoreGameObjectHierarchy( other.GameObject ).Run();
				if ( wall.Hit || wall.StartedSolid ) continue;
			}
			int damage = (int)(gunSpec.Damage * (1 - distance / radius));
			if ( damage > 0 ) other.simulation?.Confirm( Guid.NewGuid(), LabAction.Hit, Zone.Chest, damage );
		}
	}

	Vector3 ShotOrigin => WorldPosition + (InBay ? Aircraft.WorldRotation.Up : Vector3.Up) * (Duck ? 42 : 64);
	float BodyHeight => Life == Life.Incapacitated ? 34 : Duck ? 48 : 72;

	Vector3 ShotEnd( Vector3 origin, Vector3 forward, out CharacterMovement victim, out bool contact, out Vector3 normal, float range = 12000 )
	{
		var wall = Scene.Trace.Ray( origin, origin + forward * range ).IgnoreGameObjectHierarchy( GameObject ).Run();
		victim = wall.GameObject.IsValid() ? wall.GameObject.GetComponentInParent<CharacterMovement>() : null;
		float distance = wall.Hit ? wall.Distance : range;
		normal = wall.Hit ? wall.Normal : -forward;
		// CharacterController has no query collider. Limit body hits to the visible segment.
		var ray = new Ray( origin, forward );
		foreach ( var other in Scene.GetAllComponents<CharacterMovement>() )
		{
			if ( other == this || other.Invisible || other.Life is Life.Dead or Life.Respawning ) continue;
			var pos = other.WorldPosition;
			var bounds = new BBox( pos + new Vector3( -13, -13, 0 ), pos + new Vector3( 13, 13, other.BodyHeight ) );
			if ( !bounds.Trace( ray, distance, out float hit ) || hit < 0 || hit >= distance ) continue;
			distance = hit;
			victim = other;
			normal = -forward;
		}
		contact = wall.Hit || victim.IsValid();
		return origin + forward * distance;
	}

	[Rpc.Broadcast( NetFlags.HostOnly | NetFlags.Unreliable )]
	void Tracer( Vector3 origin, Vector3 end, bool hit, Vector3 normal, bool struckCharacter, CloneWeapon weapon, bool left )
	{
		if ( Application.IsDedicatedServer ) return;
		GetComponent<CharacterPresentation>().PendingShot = (origin, end, hit, normal, struckCharacter, weapon, left);
	}
}
