namespace JobAlert.Core.Entities;

/// <summary>Join row: a role a user follows. Maps to "user_roles".</summary>
public class UserRole
{
    public Guid UserId { get; set; }
    public int RoleId { get; set; }
    /// <summary>The user's main role. Jobs are matched on all roles in the same way.</summary>
    public bool IsPrimary { get; set; }
}
