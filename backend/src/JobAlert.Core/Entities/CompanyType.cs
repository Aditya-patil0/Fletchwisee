namespace JobAlert.Core.Entities;

public class CompanyType
{
    /// <summary>
    /// The type of a company found by a job search API: nobody has said yet what it is. Its jobs match every user,
    /// whatever company types they chose. Users cannot choose it; an admin can give the company its real type.
    /// </summary>
    public const short OtherId = 5;

    public short Id { get; set; }
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
}
