using System;
using Roleplay.Administration;

namespace Roleplay;

public sealed partial class CharacterLab
{
	RpChat chat;

	internal static RpChat LocalChat() => LocalLab()?.GetChat();

	RpChat GetChat()
	{
		if ( chat.IsValid() ) return chat;
		var panel = new GameObject( false, "RP Chat" ) { NetworkMode = NetworkMode.Never };
		panel.Components.Create<ScreenPanel>();
		chat = panel.Components.Create<RpChat>();
		chat.Lab = this;
		panel.Enabled = true;
		return chat;
	}

	internal InteractionAction SpeechMode { get; set; } = InteractionAction.Speak;

	internal void SubmitChat( string text )
	{
		if ( Authority ) HandleChat( Connection.Local, text, SpeechMode );
		else RequestChat( text, SpeechMode );
	}

	[Rpc.Host( NetFlags.Reliable )]
	void RequestChat( string text, InteractionAction mode ) => HandleChat( Rpc.Caller, text, mode );

	internal static Vector3 ChatEye( CharacterMovement pawn ) =>
		pawn.WorldPosition + Vector3.Up * (pawn.Duck ? 42 : 64);

	internal bool ChatBlocked( CharacterMovement from, CharacterMovement to ) =>
		Scene.Trace.Ray( ChatEye( from ), ChatEye( to ) )
			.IgnoreGameObjectHierarchy( from.GameObject ).IgnoreGameObjectHierarchy( to.GameObject )
			.WithoutTags( "rp-character", "trigger" ).Run().Hit;

	void HandleChat( Connection peer, string raw, InteractionAction mode )
	{
		if ( !Authority || peer == null || !sessions.TryGetValue( peer, out var sender ) ||
			!sender.Pawn.IsValid() || !sender.ChatLimit.Allow( RealTime.NowDouble ) || !Current( sender ) ) return;

		void Notice( string message ) => DeliverChat( peer, default, "notice", "", message );
		if ( DedicatedAdministration.Restriction( peer, "mute" ) != null )
		{
			Notice( "Вам запрещено писать в чат." );
			return;
		}
		var command = ChatCommand.Parse( raw, out var body );
		if ( command == ChatCommand.Speech && mode is InteractionAction.Whisper or InteractionAction.Shout )
			command = Array.Find( ChatCommand.Commands, c => c.Name == (mode == InteractionAction.Whisper ? "/w" : "/y") );
		if ( command == null )
		{
			Notice( "Проверьте команду и текст сообщения. Введите / для подсказки." );
			return;
		}
		var pawn = sender.Pawn;
		if ( !command.Ooc && (pawn.Unconscious || pawn.Life is Life.Dead or Life.Respawning) )
		{
			Notice( "В этом состоянии доступны только /looc и /ooc." );
			return;
		}

		var rank = sender.Guest || units == null || personnel == null ? "" : personnel.Label( units.Record( sender.Character ).Rank );
		var author = sender.Guest ? "Гость" : command.Name is "/me" or "/do" ? pawn.CharacterNumber
			: $"{rank} «{pawn.Callsign}» №{pawn.CharacterNumber}".Trim();
		if ( command.Name == "/try" )
			body += Game.Random.Int( 0, 1 ) == 0 ? " — Удачно" : " — Неудачно";

		foreach ( var (target, session) in sessions )
		{
			var other = session.Pawn;
			if ( !other.IsValid() || !Current( session ) ) continue;
			if ( target != peer && command.Name != "/ooc" )
			{
				float meters = pawn.WorldPosition.Distance( other.WorldPosition ) * 0.0254f;
				if ( meters > command.Range || !command.Reaches( meters, !command.Ooc && ChatBlocked( pawn, other ) ) ) continue;
			}
			DeliverChat( target, command.Overhead && !pawn.Invisible ? pawn.GameObject.Id : default, command.Name, author, body );
		}
	}

	void DeliverChat( Connection peer, Guid actor, string channel, string author, string body )
	{
		if ( peer == Connection.Local ) GetChat().Add( actor, channel, author, body );
		else using ( Rpc.FilterInclude( peer ) ) ReceiveChat( actor, channel, author, body );
	}

	[Rpc.Broadcast( NetFlags.HostOnly | NetFlags.Reliable )]
	void ReceiveChat( Guid actor, string channel, string author, string body )
	{
		if ( !Application.IsDedicatedServer ) GetChat().Add( actor, channel, author, body );
	}
}
