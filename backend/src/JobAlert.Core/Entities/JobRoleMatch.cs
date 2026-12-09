namespace JobAlert.Core.Entities;

/// <summary>
/// Which roles a job matches. Maps to the "job_roles" table. The fetch worker computes it once
/// when a job is inserted, and the prepare worker joins it instead of matching text per user.
/// Named JobRoleMatch because JobRole is the entity for the "roles" table.
/// </summary>
public class JobRoleMatch
{
    public long JobId { get; set; }
    public int RoleId { get; set; }
}
