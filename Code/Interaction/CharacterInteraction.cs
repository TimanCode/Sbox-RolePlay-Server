using System;
using static Roleplay.InteractionAction;

namespace Roleplay;

public sealed partial class CharacterMovement
{
	internal Vector3 InteractionRay( Vector3 start, Vector3 forward, float range, out CharacterMovement other )
		=> ShotEnd( start, forward, out other, out _, out _, range );

	internal bool InReach( CharacterMovement other ) => !other.Invisible && other.Life is Life.Alive or Life.Incapacitated
		&& WorldPosition.Distance( other.WorldPosition ) <= 118.11f;

	double gestureStart = -10;
	bool nodding;

	[Rpc.Broadcast( NetFlags.HostOnly | NetFlags.Reliable )]
	internal void Gesture( bool nod )
	{
		gestureStart = RealTime.NowDouble;
		nodding = nod;
	}

	internal Vector2 HeadGesture()
	{
		float t = (float)(RealTime.NowDouble - gestureStart) / 1.1f;
		if ( t < 0 || t >= 1 || Life != Life.Alive || Unconscious ) return default;
		float wave = MathF.Sin( t * MathF.PI * 4 ) * MathF.Sin( t * MathF.PI );
		return nodding ? new Vector2( 0, wave * 22 ) : new Vector2( wave * 32, 0 );
	}
}

public sealed partial class CharacterLab
{
	internal void Interact( InteractionAction action, Guid target )
	{
		if ( Authority ) HandleInteraction( Connection.Local, action, target );
		else RequestInteraction( action, target );
	}

	[Rpc.Host( NetFlags.Reliable )]
	void RequestInteraction( InteractionAction action, Guid target ) => HandleInteraction( Rpc.Caller, action, target );

	void HandleInteraction( Connection peer, InteractionAction action, Guid target )
	{
		if ( !Authority || peer == null || !sessions.TryGetValue( peer, out var sender ) || !Current( sender )
			|| !sender.Pawn.IsValid() || !sender.ChatLimit.Allow( RealTime.NowDouble ) ) return;
		var pawn = sender.Pawn;
		if ( pawn.Life != Life.Alive || pawn.Unconscious || pawn.Invisible || pawn.DatapadOpen || pawn.Aircraft.IsValid() ) return;
		bool self = target == pawn.GameObject.Id;
		if ( self && action is Nod or Shake )
		{
			pawn.Gesture( action == Nod );
			return;
		}

		void Notice( Connection recipient, string text ) => DeliverChat( recipient, default, "notice", "", text );
		bool delivered = false;
		foreach ( var (recipient, session) in sessions )
		{
			var other = session.Pawn;
			if ( !other.IsValid() || !Current( session ) ) continue;
			if ( self && action == ShowId ? other == pawn : other.GameObject.Id != target ) continue;
			if ( other != pawn && (!pawn.InReach( other ) || ChatBlocked( pawn, other )) ) continue;
			switch ( action )
			{
				case ShowId when !sender.Guest && !other.Unconscious && !string.IsNullOrWhiteSpace( pawn.CharacterNumber ):
					Notice( recipient, $"ID-карта · №{pawn.CharacterNumber} · «{pawn.Callsign}» {pawn.Service}" );
					delivered = true;
					break;
				case AskId when !self && !other.Unconscious:
					Notice( recipient, $"«{pawn.Callsign}» просит показать ID. Для согласия наведитесь на персонажа и выберите «Показать ID-карту» через G." );
					Notice( peer, "Запрос отправлен." );
					return;
				case Inspect:
					// Basic observation only. Treatment must check the actor's medical privileges on the host.
					var body = other.GetComponent<CharacterStats>().Simulation.Body;
					string state = body.Unconscious ? "без сознания" : "в сознании";
					string bleeding = body.Bleeding > 0 ? "кровотечение" : "кровотечения нет";
					string details = self ? $" · Ранений: {body.Wounds.Length}" : "";
					Notice( peer, $"Осмотр · {state} · {bleeding}{details}" );
					return;
			}
		}
		if ( action == ShowId ) Notice( peer, delivered ? "ID-карта показана." : "Некому показать ID-карту." );
	}
}
