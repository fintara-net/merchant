namespace PermissionApp.Domain.Enums;

[Flags]
public enum PermissionAction
{
    None = 0,
    Create = 1 << 0, // 1
    Read = 1 << 1, // 2
    Update = 1 << 2, // 4
    Delete = 1 << 3, // 8
    Export = 1 << 4, // 16
    Lock = 1 << 5, // 32
    ResetPassword = 1 << 6, // 64
    ResetTwoFactor = 1 << 7, // 128

    // Next action ever added goes here as 1 << 8, then 1 << 9, etc. Never reorder,
    // remove, or reuse an existing bit - already-persisted RolePermission rows depend
    // on these exact positions (same reason chmod's "4" has never changed meaning).

    All = -1 // all bits set, including any added later - not just Create|Read|Update|Delete
}
