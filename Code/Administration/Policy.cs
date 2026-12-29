using System;

namespace Roleplay.Administration;

public enum AdminRole { Player, Helper, Admin2, Admin3, Admin4, SeniorAdmin, DepChief, Chief }
public enum AdminAction { Duty, Read, Manage, History, UnitInspect, UnitCommander, UnitMembership, UnitRank, UnitMaterials, UnitWarehouse, UnitAudit, CharacterNumber, CharacterArchive, WarehouseInspect, WarehouseManage }
public record CommandContext( long Account, Guid Generation );
public record Decision( bool Allowed, string Code );
public interface IAuthorization
{
	Decision Evaluate( CommandContext actor, AdminAction action, long? target = null );
}
public interface IAdministrationAccess : IAuthorization
{
	event Action<AccountOocRoleChanged> RoleChanged;
	event Action<OocPolicyChanged> PolicyChanged;
	event Action<AdminDutyChanged> DutyChanged;
	event Action<AdministrativeAccessRevoked> Revoked;
	IDisposable Watch( CommandContext actor, AdminAction action, long target, Action cancel );
	bool IsAdmin( long account );
	AdminRole? GetRole( long account );
	int? GetAdminLevel( long account );
	bool HasPermission( long account, string permission );
	bool IsOnAdminDuty( long account );
	Decision CanTarget( CommandContext actor, long target, AdminAction action );
}

internal record Grants( string[] Allow, string[] Deny );
internal record Configuration( int SchemaVersion, long PolicyVersion, Dictionary<string, Grants> Roles )
{
	public static Configuration Initial()
	{
		var roles = Policy.Order.ToDictionary( r => r.ToString(), r => new Grants( [], [] ) );
		roles["Helper"] = new( [Policy.Duty], [] );
		roles["DepChief"] = new( [Policy.Read, Policy.Manage], [] );
		roles["Chief"] = new( [Policy.CharacterNumber], [] );
		return new( 1, 1, roles );
	}
}

internal sealed class Policy
{
	internal static readonly Dictionary<AdminAction, string> UnitPermissions = new()
	{
		[AdminAction.UnitInspect] = "admin.unit.inspect",
		[AdminAction.UnitCommander] = "admin.unit.commander.manage",
		[AdminAction.UnitMembership] = "admin.unit.membership.manage",
		[AdminAction.UnitRank] = "admin.unit.rank.manage",
		[AdminAction.UnitMaterials] = "admin.unit.materials.adjust",
		[AdminAction.UnitWarehouse] = "admin.unit.warehouse.adjust",
		[AdminAction.WarehouseInspect] = "admin.unit.warehouse.inspect",
		[AdminAction.WarehouseManage] = "admin.unit.warehouse.manage",
		[AdminAction.UnitAudit] = "admin.unit.audit.view"
	};
	internal const string CharacterNumber = "admin.character.number", CharacterArchive = "admin.character.archive";
	internal const string Duty = "admin.duty", Read = "admin.roles.read", Manage = "admin.roles.manage", History = "admin.audit.read";
	internal static readonly AdminRole[] Order = [AdminRole.Player, AdminRole.Helper, AdminRole.Admin2, AdminRole.Admin3,
		AdminRole.Admin4, AdminRole.SeniorAdmin, AdminRole.DepChief, AdminRole.Chief];
	readonly Dictionary<AdminRole, HashSet<string>> rights = new();
	public long Version { get; }
	public bool Allows( AdminRole role, string key ) => rights.TryGetValue( role, out var set ) && set.Contains( key );
	public string[] Permissions( AdminRole role ) => rights[role].OrderBy( x => x ).ToArray();

	public Policy( Configuration config )
	{
		if ( config?.SchemaVersion != 1 || config.PolicyVersion <= 0 || config.Roles?.Count != Order.Length )
			throw new ArgumentException();
		Version = config.PolicyVersion;
		var allow = new HashSet<string>();
		var deny = new HashSet<string>();
		foreach ( var role in Order )
		{
			var row = config.Roles[role.ToString()];
			var keys = row.Allow.Concat( row.Deny ).ToArray();
			if ( keys.Length != keys.Distinct().Count() || keys.Any( k => k is not (Duty or Read or Manage or History or CharacterNumber or CharacterArchive) && !UnitPermissions.ContainsValue( k ) )
				|| role == AdminRole.Player && row.Allow.Length > 0
				|| role < AdminRole.DepChief && row.Allow.Any( k => k is Manage or Read ) )
				throw new ArgumentException();
			allow.UnionWith( row.Allow );
			deny.UnionWith( row.Deny );
			allow.ExceptWith( deny );
			rights.Add( role, new( allow ) );
		}
	}
}
