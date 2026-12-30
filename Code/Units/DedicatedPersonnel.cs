using System;
using System.Linq;
using Roleplay.Administration;
using Roleplay.Units;
using UnitCommand = Roleplay.Units.Command;
using static Roleplay.Units.Operation;

namespace Roleplay;

public sealed partial class CharacterLab
{
	Personnel personnel;
	PersonnelConfig personnelConfig;

	void StartPersonnel()
	{
		personnelConfig = PersonnelConfig.Default();
		if ( Application.IsDedicatedServer )
		{
			const string path = "units/personnel.json";
			FileSystem.Data.CreateDirectory( "units" );
			if ( !FileSystem.Data.FileExists( path ) ) FileSystem.Data.WriteAllText( path, Json.Serialize( personnelConfig ) );
			personnelConfig = Json.Deserialize<PersonnelConfig>( FileSystem.Data.ReadAllText( path ) );
		}
		personnel = new( personnelConfig );
		var definitions = personnel.Definitions( personnelConfig );
		var policy = new PersonnelPolicy( this );
		stock = new( AtWarehouse, raw => Json.Deserialize<InventoryData>( raw ), data => Json.Serialize( data ), SampleStock && EditorPreview );
		if ( Application.IsDedicatedServer ) StartUnits( definitions, personnel, policy, stock );
		else
		{
			unitPolicy = policy;
			units = new( definitions, new PreviewStore( PreviewLoadout() ), personnel, new ServerAccess( this ), stock );
		}
		UpdateParcels();
		units.Committed += e =>
		{
			if ( registry.Active( e.Subject ) is not { } entry ) return;
			foreach ( var s in sessions.Values )
				if ( s.Character == e.Subject && Current( s ) ) BindService( s );
			RefreshCards( entry.Account );
		};
	}

	sealed class PreviewStore( Units.Snapshot initial ) : Persistence.ICommitStore<Units.Snapshot>
	{
		public Units.Snapshot Load() => initial;
		public void Commit( Units.Snapshot snapshot ) { }
	}

	sealed class PersonnelPolicy( CharacterLab lab ) : IUnitPolicy
	{
		public event Action Changed { add { } remove { } }
		public bool Known( string policy ) => policy == "personnel";
		public long? AccountOf( Guid id ) => lab.registry.Active( id )?.Account;
		public bool Evaluate( Guid id, string rank, Units.Position position, Units.Definition definition, string right )
		{
			if ( AccountOf( id ) == null ) return false;
			return right switch
			{
				"unit.transfer.request" or "unit.roster.view" => true,
				"unit.warehouse.view" => true,
				"unit.promote" or "unit.demote" => lab.personnelConfig.RankManagers.Contains( rank ),
				"unit.invite" or "unit.transfer.approve" or "unit.discharge.resolve" or "unit.kick" =>
					position is Units.Position.Commander or Units.Position.Deputy,
				"unit.deputy.manage" => position == Units.Position.Commander,
				_ => false
			};
		}

		public bool Admit( Actor actor, UnitCommand command )
		{
			var session = lab.sessions.Values.FirstOrDefault( s => s.Character == actor.Character );
			if ( session == null || !lab.Current( session ) || RealTime.NowDouble < session.NextPersonnel ) return false;
			session.NextPersonnel = RealTime.NowDouble + 0.25;
			return command == null || !(command.Reason?.Length > 160 || command.Value?.Length > 32 || command.Unit?.Length > 32);
		}
		public bool Confirmed( Actor actor, UnitCommand command ) =>
			lab.sessions.Values.Any( s => s.Character == actor.Character && s.Confirmed == command );
		public void Denied( Actor actor, UnitCommand command, string code ) =>
			Log.Warning( $"Personnel {actor?.Character} {command?.Action} {code}" );
	}

	string ServiceLabel( Guid id )
	{
		if ( units == null || personnel == null ) return "Служебные данные недоступны";
		var record = units.Record( id );
		return personnel.Label( record.Rank ) + (record.Unit == null ? "" : $" · {record.Unit.ToUpperInvariant()}");
	}

	void BindService( Session session )
	{
		if ( !session.Guest ) session.Pawn.Service = ServiceLabel( session.Character );
	}

	[ConCmd( "rp_personnel" )]
	static void PersonnelCommand( string action = "me", string target = "", string value = "", string reason = "" )
	{
		var lab = LocalLab();
		if ( !lab.IsValid() ) return;
		if ( Authority ) lab.HandlePersonnel( Connection.Local, action, target, value, reason );
		else lab.RequestPersonnel( action, target, value, reason );
	}

	[Rpc.Host]
	void RequestPersonnel( string action, string target, string value, string reason ) =>
		HandlePersonnel( Rpc.Caller, action, target, value, reason );

	void HandlePersonnel( Connection peer, string action, string target, string value, string reason )
	{
		if ( !Authority || units == null || personnel == null || ResolveUnitActor( peer ) is not { } actor ||
			action == null || action.Length > 24 || target == null || target.Length > 36 ||
			value == null || value.Length > 32 || reason == null || reason.Length > 160 ) return;
		var session = sessions[peer];
		if ( RealTime.NowDouble < session.NextPersonnel ) return;
		string message;
		try { message = PersonnelAction( actor, session, action, target, value, reason ); }
		catch ( Exception error ) { Log.Error( error ); message = "Ошибка кадровой службы"; }
		if ( peer == Connection.Local ) Log.Info( message );
		else using ( Rpc.FilterInclude( peer ) ) CharacterNotice( message );
	}

	static string PositionName( Units.Position position ) => position switch
	{
		Units.Position.Commander => "Командир",
		Units.Position.Deputy => "Заместитель",
		_ => "Без должности"
	};

	string HistoryLine( ServiceEvent e )
	{
		string description = e.Action switch
		{
			Enroll or Accept => "Зачисление",
			Kick or Expel => "Увольнение",
			Approve => e.After.StartsWith( "Approved/" ) ? "Увольнение" : "Перевод",
			Promote => "Повышение",
			Demote => "Понижение",
			SetRank => "Изменение звания",
			_ => "Изменение должности"
		};
		string Display( string text ) => text.Replace( "Committed/", "" ).Replace( "Approved/", "" )
			.Replace( " · None", "" ).Replace( " · Commander", " · Командир" ).Replace( " · Deputy", " · Заместитель" );
		var by = registry.Active( e.By )?.Card.Number ?? e.By.ToString();
		return $"{e.At:u} {description} | {Display( e.Before )} → {Display( e.After )} | {by} | {e.Reason}";
	}

	string PersonnelAction( Actor actor, Session session, string action, string target, string value, string reason )
	{
		var id = actor.Character;
		if ( action is "me" or "history" or "requests" )
		{
			session.NextPersonnel = RealTime.NowDouble + 0.25;
			int.TryParse( target, out int offset );
			offset = Math.Max( 0, offset );
			if ( action == "history" ) return "История службы\n" + string.Join( "\n", units.ServiceHistory( id, offset )
				.Select( HistoryLine ) );
			if ( action == "requests" )
			{
				var page = units.Page( actor, offset );
				return "Приглашения и заявки\n" + string.Join( "\n", page.Invitations.Select( i => $"{i.Id} {i.Unit}" )
					.Concat( page.Requests.Select( r => $"{r.Id} {registry.Active( r.Character )?.Card.Number} {r.Source} → {r.Destination ?? "CT (увольнение)"} {r.RequestedRank}" ) ) );
			}
			return $"{session.Pawn.CharacterNumber} {session.Pawn.Callsign} | {ServiceLabel( id )} | {PositionName( units.Record( id ).Position )}";
		}

		if ( action == "confirm" )
		{
			var pending = session.PendingPersonnel;
			session.PendingPersonnel = null;
			if ( pending == null || pending.Request.ToString() != target || session.ConfirmUntil < RealTime.NowDouble ||
				units.Record( pending.Target ) != session.PreviewRecord ) return "Подтверждение недействительно";
			session.Confirmed = pending;
			try { return units.Execute( actor, pending ).Code; }
			finally { session.Confirmed = null; }
		}

		if ( !Enum.TryParse<Units.Operation>( action, true, out var op ) || !Enum.IsDefined( op ) ||
			!string.Equals( action, op.ToString(), StringComparison.OrdinalIgnoreCase ) ) return "Неизвестная команда";
		Guid subject = default;
		string unit = null;
		string rank = null;
		switch ( op )
		{
			case Transfer: unit = target; rank = value is "" or "-" ? null : value; break;
			case Discharge: break;
			case Accept: case Decline: case CancelInvite: case Cancel: case Approve: case Reject:
				if ( !Guid.TryParse( target, out subject ) ) return "Укажите ID заявки";
				break;
			case Invite: case Promote: case Demote: case Kick: case Deputy: case RemoveDeputy:
			case Enroll: case Expel: case AssignCommander: case RemoveCommander: case SetRank:
				if ( registry.Find( target ) is not { } entry ) return "Укажите номер CT-XX-XXXX";
				subject = entry.Card.Id;
				if ( op is Promote or Demote or SetRank ) rank = value;
				if ( op == Enroll ) unit = value is "" or "-" ? personnel.BaseUnit : value;
				if ( op is Expel or AssignCommander or RemoveCommander or SetRank ) unit = units.Record( subject ).Unit;
				break;
			default: return "Недоступно";
		}
		var command = new UnitCommand( Guid.NewGuid(), op, subject, unit, rank, reason );
		if ( AdminRight( op ) != null )
		{
			session.NextPersonnel = RealTime.NowDouble + 0.25;
			if ( string.IsNullOrWhiteSpace( reason ) ) return "Укажите причину";
			if ( !EditorPreview && !CanAdminister( actor, AdminRight( op ), command ) ) return "Нет доступа";
			session.PendingPersonnel = command;
			session.PreviewRecord = units.Record( subject );
			session.ConfirmUntil = RealTime.NowDouble + 30;
			return $"{op} {target} {unit} {rank} | rp_personnel confirm {command.Request}";
		}
		var result = units.Execute( actor, command );
		return result.Id == Guid.Empty ? result.Code : $"{result.Code} {result.Id}";
	}

	static string AdminRight( Units.Operation op ) => op switch
	{
		Enroll or Expel => "admin.unit.membership.manage",
		AssignCommander or RemoveCommander => "admin.unit.commander.manage",
		SetRank => "admin.unit.rank.manage",
		_ => null
	};

	static bool EditorPreview => Game.IsEditor && !Application.IsDedicatedServer && !Networking.IsActive;
	bool CanAdminister( Actor actor, string permission, UnitCommand command )
	{
		var action = Policy.UnitPermissions.Single( p => p.Value == permission ).Key;
		long? target = null;
		if ( action is not (AdminAction.UnitMaterials or AdminAction.UnitWarehouse) )
		{
			target = unitPolicy.AccountOf( command.Target );
			if ( target is not > 0 ) return false;
		}
		return DedicatedAdministration.Access?.Evaluate( actor.Account, action, target ).Allowed == true;
	}
}
