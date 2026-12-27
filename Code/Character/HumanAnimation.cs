using Sandbox.Animation;

namespace Roleplay;

internal static class HumanAnimation
{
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
