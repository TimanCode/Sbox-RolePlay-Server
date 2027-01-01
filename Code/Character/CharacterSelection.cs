using System;
using System.Linq;
using Roleplay.Administration;
using Roleplay.Persistence;
using Sandbox.Utility;

namespace Roleplay;

internal record SelectionCard( Guid Id, int Slot, string Number, string Callsign, string Service );

public sealed partial class CharacterLab
{
	CharacterTerminal terminal;
	MouseVisibility priorMouse;
	bool waiting;
	double nextPoll;

	static CharacterRegistry LoadRegistry()
	{
		if ( !Application.IsDedicatedServer ) return new( null );
		const string folder = "character-registry/";
		FileSystem.Data.CreateDirectory( "character-registry" );
		string Read( string path ) => FileSystem.Data.FileExists( folder + path ) ? FileSystem.Data.ReadAllText( folder + path ) : null;
		void Write( string path, string value ) => FileSystem.Data.WriteAllText( folder + path, value );
		var legacy = new CommitStore<CharacterLedger>( Read, Write, x => Json.Serialize( x ), x => Json.Deserialize<CharacterLedger>( x ),
			x => Json.Serialize( x ), x => Json.Deserialize<Envelope>( x ), x => Crc32.FromString( x ), journal: true );
		return new( new PostgresStore<CharacterLedger>( "registry", legacy.Load ) );
	}

	bool Current( Session session ) => session.State == Phase.Playing &&
		(session.Guest || registry?.Active( session.Character )?.Account == session.Account);

	static void StorageFailure( Connection peer, Session session, Exception error )
	{
		Log.Error( error );
		session.State = Phase.Disconnecting;
		peer.Kick( "Character storage unavailable" );
	}

	void OpenTerminal()
	{
		var ui = new GameObject( false, "Character selection" );
		ui.NetworkMode = NetworkMode.Never;
		ui.Components.Create<ScreenPanel>().ZIndex = 200;
		terminal = ui.Components.Create<CharacterTerminal>();
		terminal.Lab = this;
		priorMouse = Mouse.Visibility;
		waiting = true;
		ui.Enabled = true;
	}

	void CloseTerminal()
	{
		if ( !terminal.IsValid() ) return;
		terminal.GameObject.Destroy();
		terminal = null;
		Mouse.Visibility = priorMouse;
	}

	protected override void OnUpdate()
	{
		if ( !terminal.IsValid() ) return;
		Mouse.Visibility = MouseVisibility.Visible;
		if ( !waiting || RealTime.NowDouble < nextPoll || Connection.Local == null ) return;
		nextPoll = RealTime.NowDouble + 1;
		SubmitCharacter( "list", Guid.Empty, 0, Guid.Empty, "" );
	}

	internal void SubmitCharacter( string action, Guid token, int slot, Guid id, string name )
	{
		if ( Authority ) HandleCharacter( Connection.Local, action, token, slot, id, name );
		else RequestCharacter( action, token, slot, id, name );
	}

	[Rpc.Host]
	void RequestCharacter( string action, Guid token, int slot, Guid id, string name ) =>
		HandleCharacter( Rpc.Caller, action, token, slot, id, name );

	void HandleCharacter( Connection peer, string action, Guid token, int slot, Guid id, string name )
	{
		if ( !Authority || peer == null || !sessions.TryGetValue( peer, out var s ) ||
			(!peer.IsActive && peer != Connection.Local) || action == null || action.Length > 10 || name == null || name.Length > 32 ) return;
		if ( RealTime.NowDouble < s.NextIntent && action == "list" ) return;
		if ( action != "list" && RealTime.NowDouble < s.NextMutation ) return;
		if ( s.State == Phase.Playing && action == "list" )
		{
			s.NextIntent = RealTime.NowDouble + 1;
			SendCards( peer, s, null );
			return;
		}
		if ( s.State != Phase.CharacterSelection || Application.IsDedicatedServer && !StorageReady ) return;
		if ( action != "list" ) s.NextMutation = RealTime.NowDouble + 0.15;
		else s.NextIntent = RealTime.NowDouble + 0.1;
		try
		{
			string error = null;
			if ( action != "list" && token != s.Token ) error = "Список обновился. Повторите выбор";
			else if ( action == "create" ) error = registry.Create( s.Account, slot, name.Trim() );
			else if ( action == "rename" ) error = registry.Rename( s.Account, id, name.Trim() );
			else if ( action == "play" && registry.Active( id )?.Account == s.Account )
			{
				bool restart = false;
				if ( Application.IsDedicatedServer && !savedStats.ContainsKey( id ) && CharacterFiles.Load( s.Account, id ) is { } record )
				{
					restart = true;
					savedStats[id] = record.Save;
					if ( record.Position.HasValue ) lastPositions[id] = record.Position.Value;
				}
				s.Character = id;
				Spawn( peer, s, restart );
			}
			else if ( action != "list" ) error = "Персонаж недоступен";
			if ( action != "list" ) s.Token = Guid.NewGuid();
			SendCards( peer, s, error );
		}
		catch ( Exception error ) { StorageFailure( peer, s, error ); }
	}

	void SendCards( Connection peer, Session session, string error )
	{
		var cards = session.State == Phase.CharacterSelection ? Json.Serialize( registry.Cards( session.Account )
			.Select( c => new SelectionCard( c.Id, c.Slot, c.Number, c.Callsign, ServiceLabel( c.Id ) ) ).ToArray() ) : "";
		if ( peer == Connection.Local ) ShowCards( cards, session.Token, error );
		else using ( Rpc.FilterInclude( peer ) ) ReceiveCards( cards, session.Token, error ?? "" );
	}

	[Rpc.Broadcast( NetFlags.HostOnly | NetFlags.Reliable )]
	void ReceiveCards( string cards, Guid token, string error ) => ShowCards( cards, token, error );

	void ShowCards( string cards, Guid token, string error )
	{
		waiting = false;
		if ( string.IsNullOrEmpty( cards ) ) CloseTerminal();
		else if ( terminal.IsValid() ) terminal.Display( Json.Deserialize<SelectionCard[]>( cards ), token, error );
	}

	// Trusted server integrations provide the immutable character id and an audit reference.
	internal string ChangeCharacterNumber( Guid id, string number, string source )
	{
		if ( !Authority || registry == null ) return "Нет доступа";
		var result = registry.Renumber( id, number, source );
		if ( result == null )
		{
			foreach ( var s in sessions.Values )
				if ( s.Character == id && Current( s ) ) s.Pawn.CharacterNumber = number;
			units?.Refresh();
			RefreshCards( registry.Active( id ).Account );
		}
		return result;
	}

	void RefreshCards( long account )
	{
		foreach ( var pair in sessions )
			if ( pair.Value.Account == account && pair.Value.State == Phase.CharacterSelection )
			{
				pair.Value.Token = Guid.NewGuid();
				SendCards( pair.Key, pair.Value, null );
			}
	}

	[ConCmd( "rp_character_number" )]
	static void NumberCommand( string current, string replacement, string confirm = "" ) =>
		LocalLab()?.ManageCharacter( current, replacement, false, confirm );

	[ConCmd( "rp_character_archive" )]
	static void ArchiveCommand( string current, string confirm = "" ) =>
		LocalLab()?.ManageCharacter( current, "", true, confirm );

	internal static CharacterLab LocalLab() => !Application.IsDedicatedServer && Game.ActiveScene.IsValid()
		? Game.ActiveScene.GetAllComponents<CharacterLab>().FirstOrDefault() : null;

	[Rpc.Host]
	void ManageCharacter( string current, string value, bool archive, string confirm )
	{
		var peer = Rpc.Caller;
		if ( !Authority || peer == null || !sessions.TryGetValue( peer, out var actor ) || !Current( actor ) ||
			actor.Guest || RealTime.NowDouble < actor.NextIntent || !CharacterRegistry.ValidNumber( current ) || value == null || value.Length > 24 || confirm == null || confirm.Length > 36 ) return;
		actor.NextIntent = RealTime.NowDouble + 0.5;
		var context = DedicatedAdministration.ContextFor( peer );
		var action = archive ? AdminAction.CharacterArchive : AdminAction.CharacterNumber;
		var target = registry.Find( current );
		string result = "Нет доступа или персонаж недоступен";
		try
		{
			if ( context != null && target != null && DedicatedAdministration.Access?.Evaluate( context, action, target.Account ).Allowed == true )
			{
				if ( confirm.Length == 0 ) result = $"{current} {target.Card.Callsign} | {target.Card.Id}";
				else if ( Guid.TryParse( confirm, out var id ) && id == target.Card.Id )
				{
					if ( !archive ) result = ChangeCharacterNumber( target.Card.Id, value, context.Account.ToString() );
					else result = ArchiveCharacter( target, context.Account );
				}
			}
		}
		catch ( Exception e ) { Log.Error( e ); result = "Ошибка хранилища"; }
		using ( Rpc.FilterInclude( peer ) ) CharacterNotice( result ?? "Изменения сохранены" );
	}

	string ArchiveCharacter( CharacterEntry target, long actor )
	{
		var online = sessions.FirstOrDefault( p => p.Value.Character == target.Card.Id );
		if ( online.Value != null && !Save( online.Value ) ) return "Не удалось сохранить персонажа";
		if ( !StorageReady ) return "Хранилище недоступно";
		units.ArchiveCharacter( target.Card.Id, ( unitStore, snapshot ) =>
		{
			var error = registry.Archive( target.Card.Id, actor, ( characterStore, ledger ) =>
				((PostgresStore<CharacterLedger>)characterStore).CommitArchive( ledger,
					(PostgresStore<Units.Snapshot>)unitStore, snapshot ) );
			if ( error != null ) throw new InvalidOperationException( error );
		} );
		if ( online.Value != null )
		{
			online.Value.State = Phase.Disconnecting;
			online.Key.Kick( "Персонаж отправлен в архив" );
		}
		RefreshCards( target.Account );
		return null;
	}

	[Rpc.Broadcast( NetFlags.HostOnly | NetFlags.Reliable )]
	void CharacterNotice( string text ) => Log.Info( text );
}
