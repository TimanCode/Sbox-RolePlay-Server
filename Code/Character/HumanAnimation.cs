using Sandbox.Animation;

namespace Roleplay;

internal static class HumanAnimation
{
	internal const string CombatGraph = "models/animations/clone_combat/human_clone_combat.ag";

	internal static void HoldType( GraphParameters p, string holdtype ) =>
		p.Set( "holdtype", string.IsNullOrEmpty( holdtype ) ? "none" : holdtype );

	internal static void Weapon( GraphParameters p, CloneWeapon weapon, bool aim, bool fire, bool reload, bool pad, float lookWeight = 0, bool bf2HoldType = false )
	{
		p.Set( "holdtype", CloneWeaponCatalog.Get( weapon ).HoldTypeFor( bf2HoldType ) );
		p.Set( "b_aim", aim );
		p.Set( "b_carbine", weapon == CloneWeapon.DC15S );
		p.Set( "b_wide_stock", weapon is CloneWeapon.DC15X or CloneWeapon.WestarM5 or CloneWeapon.DC17m );
		p.Set( "b_bandage", weapon == CloneWeapon.BactaBandage );
		p.Set( "b_spray", weapon == CloneWeapon.BactaSpray );
		p.Set( "b_injector", weapon == CloneWeapon.BactaInjector );
		p.Set( "combat_look", weapon != CloneWeapon.None && !pad ? lookWeight : 0f );
		p.Set( "b_fire", fire && !pad );
		p.Set( "b_reload", reload && !pad );
		p.Set( "datapad_open", pad );
	}

	internal static void Air( GraphParameters p, bool grounded, bool jump, float vertical, bool landing, string direction )
	{
		p.Set( "b_grounded", grounded );
		p.Set( "b_jump", jump );
		p.Set( "airborne_vel_z", vertical );
		p.Set( "land_type", direction );
		p.Set( "b_landing", landing );
	}

	internal static void Bind( SkinnedModelRenderer body, string path = "models/citizen_human/animgraphs/human.ag" )
	{
		var graph = Graph.Load( path );
		if ( graph?.IsValid != true )
		{
			Log.Error( $"Could not load the Human animation graph ({path})" );
			return;
		}
		if ( body.Animation.Graph != graph ) body.Animation.Graph = graph;
		body.UseAnimGraph = true;
	}

	internal static void Motion( GraphParameters parameters, Rotation basis, Vector3 velocity, Vector3 wish )
	{
		parameters.Set( "move_groundspeed", velocity.WithZ( 0 ).Length );
		parameters.Set( "move_x", basis.Forward.Dot( velocity ) );
		parameters.Set( "move_y", basis.Right.Dot( velocity ) );
		parameters.Set( "move_z", velocity.z );
		parameters.Set( "wish_x", basis.Forward.Dot( wish ) );
		parameters.Set( "wish_y", basis.Right.Dot( wish ) );
		parameters.Set( "wish_z", wish.z );
		parameters.Set( "wish_groundspeed", wish.WithZ( 0 ).Length );
	}

	internal static void Look( GraphParameters parameters, float yaw, float pitch, float bodyWeight, float headWeight )
	{
		parameters.Set( "aim_body_yaw", yaw );
		parameters.Set( "aim_body_pitch", pitch );
		parameters.Set( "aim_body_weight", bodyWeight );
		parameters.Set( "aim_head_yaw", yaw );
		parameters.Set( "aim_head_pitch", pitch );
		parameters.Set( "aim_head_weight", headWeight );
	}
}
