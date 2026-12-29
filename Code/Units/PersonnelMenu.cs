using System;
using Roleplay.Administration;
using Roleplay.Units;

namespace Roleplay;

internal record StaffRow( Guid Id, string Number, string Callsign, string Grade, string Position );
internal record StaffRequest( string Id, string Title, bool Invitation, bool Own );
internal record StaffPage( string Identity, string Service, string Position, string Unit, StaffRow[] Roster,
	StaffRequest[] Requests, string[] History, string[] Actions, Grade[] Grades, Dictionary<string,string> Units,
	string Notice, string Confirmation, long Revision, StockReport Stock, string[] Journal );

public sealed partial class CharacterLab
{
	internal event Action<StaffPage> StaffChanged;

	internal void SubmitStaff( string action, string target, string value, string reason, int offset, long revision, Guid selected )
	{
		if ( Authority ) HandleStaff( Connection.Local, action, target, value, reason, offset, revision, selected );
		else RequestStaff( action, target, value, reason, offset, revision, selected );
	}

	[Rpc.Host]
	void RequestStaff( string action, string target, string value, string reason, int offset, long revision, Guid selected ) =>
		HandleStaff( Rpc.Caller, action, target, value, reason, offset, revision, selected );

	void HandleStaff( Connection peer, string action, string target, string value, string reason, int offset, long revision, Guid selected )
	{
		if ( !Authority || units == null || personnel == null || ResolveUnitActor( peer ) is not { } actor ||
			action is not { Length: <= 24 } || target is not { Length: <= 36 } || value is not { Length: <= 32 } ||
			reason is not { Length: <= 160 } || offset < 0 ) return;
		var session = sessions[peer];
		if ( RealTime.NowDouble < session.NextPersonnel ) return;
		try
		{
			var page = units.Page( actor, offset );
			string notice = "", confirmation = "";
			if ( action != "" )
			{
				if ( revision != page.Revision || selected != Guid.Empty && registry.Find( target )?.Card.Id != selected ) notice = "Данные изменились. Проверьте выбор и повторите действие";
				else
				{
					notice = action is ("warehouse" or "craft" or "crate") && value is "0" or "1"
						? units.Execute( actor, new( Guid.NewGuid(), Units.Operation.WarehouseAccess,
							Value: target, Reason: action, Delta: value == "1" ? 1 : 0, SourceRevision: revision ) ).Code
						: PersonnelAction( actor, session, action, target, value, reason );
					if ( session.PendingPersonnel is { } pending && notice.EndsWith( $"confirm {pending.Request}" ) )
					{
						confirmation = pending.Request.ToString();
						notice = $"Подтвердите действие для {target} · {value}";
					}
					page = units.Page( actor, offset );
				}
			}
			session.NextPersonnel = RealTime.NowDouble + 0.25;
			var record = units.Record( actor.Character );
			var definition = record.Unit == null ? null : personnel.Definitions( personnelConfig ).First( d => d.Id == record.Unit );
			var actions = new List<string>();
			void Allow( string op, string right )
			{
				if ( record.Unit != null && unitPolicy.Evaluate( actor.Character, record.Rank, record.Position,
					definition, "unit." + right ) ) actions.Add( op );
			}
			Allow( "invite", "invite" );
			Allow( "promote", "promote" );
			Allow( "demote", "demote" );
			if ( record.Unit != personnel.BaseUnit ) Allow( "kick", "kick" );
			Allow( "deputy", "deputy.manage" );
			Allow( "removedeputy", "deputy.manage" );
			foreach ( var op in new[] { Units.Operation.Enroll, Units.Operation.SetRank, Units.Operation.Expel,
				Units.Operation.AssignCommander, Units.Operation.RemoveCommander } )
			{
				var access = DedicatedAdministration.Access;
				if ( EditorPreview || access != null && access.IsOnAdminDuty( actor.Account.Account ) &&
					access.HasPermission( actor.Account.Account, AdminRight( op ) ) ) actions.Add( op.ToString().ToLowerInvariant() );
			}
			var rows = (page.Members ?? []).Select( m =>
			{
				var card = registry.Active( m.Character )?.Card;
				return new StaffRow( m.Character, card?.Number, card?.Callsign ?? "Архив", personnel.Label( m.Rank ), PositionName( m.Position ) );
			} ).ToArray();
			var requests = page.Invitations.Select( i => new StaffRequest( i.Id.ToString(),
				$"Приглашение · {personnelConfig.Units[i.Unit]}", true, true ) ).Concat( page.Requests.Select( r =>
				new StaffRequest( r.Id.ToString(), $"{registry.Active( r.Character )?.Card.Number} · {r.Source} → {r.Destination ?? "Увольнение в CT"} {r.RequestedRank}",
					false, actor.Character == r.Character ) ) ).ToArray();
			var report = units.Report( actor, offset );
			var journal = JournalLines( report );
			var result = new StaffPage( $"{session.Pawn.CharacterNumber}   {session.Pawn.Callsign}", ServiceLabel( actor.Character ),
				PositionName( record.Position ), record.Unit, rows, requests, units.ServiceHistory( actor.Character, offset ).Select( HistoryLine ).ToArray(),
				actions.ToArray(), personnelConfig.Grades.Skip( 1 ).ToArray(), personnelConfig.Units, notice, confirmation, page.Revision, report, journal );
			units.SubscribeStaff( actor, () => ClearStaff( peer ) );
			if ( peer == Connection.Local ) StaffChanged?.Invoke( result );
			else using ( Rpc.FilterInclude( peer ) ) ReceiveStaff( Json.Serialize( result ) );
		}
		catch ( Exception error ) { Log.Error( error ); ClearStaff( peer ); }
	}

	string[] JournalLines( StockReport report ) => report?.Journal.Select( e =>
	{
		var card = registry.Active( e.Character )?.Card;
		var name = card == null ? e.Character.ToString() : $"{card.Number} {card.Callsign}";
		return $"{e.Utc:dd.MM.yyyy HH:mm} UTC   /   {(e.Admin ? "[Админ] " : "")}{name}   /   {(e.Deposit ? "Сдал" : "Забрал")}   /   {e.Name}{(e.Count > 0 ? $" × {e.Count}" : "")}";
	} ).ToArray();

	void ClearStaff( Connection peer )
	{
		if ( peer == Connection.Local ) StaffChanged?.Invoke( null );
		else if ( peer.IsActive ) using ( Rpc.FilterInclude( peer ) ) ReceiveStaff( "" );
	}

	[Rpc.Broadcast( NetFlags.HostOnly | NetFlags.Reliable )]
	void ReceiveStaff( string raw ) => StaffChanged?.Invoke( string.IsNullOrEmpty( raw ) ? null : Json.Deserialize<StaffPage>( raw ) );
}
