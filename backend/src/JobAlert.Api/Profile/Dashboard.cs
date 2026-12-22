using JobAlert.Api.Controllers;

namespace JobAlert.Api.Profile;

/// <summary>Everything the app shows after sign-in, in one answer, so it needs no further calls.</summary>
/// <param name="Profile">Null until onboarding step 1 is saved. The same goes for the next two.</param>
/// <param name="Roles">Names of the roles the user can choose from.</param>
/// <param name="Jobs">Empty until onboarding is complete.</param>
/// <param name="HasMoreJobs">True if more jobs match than are included.</param>
/// <param name="AlertsEnabled">False while the user paused the alerts or is unsubscribed.</param>
/// <param name="Unsubscribed">True if the alerts are off because the user unsubscribed from an email.</param>
/// <param name="AlertSlots">The alert times that are switched on (morning, afternoon, evening), earliest first.</param>
/// <param name="Limits">How much the profile forms accept, set by the admins.</param>
/// <param name="OnDemandPending">True while an on-demand email was asked for and has not been sent yet.</param>
public record Dashboard(
    CurrentUser User,
    ProfileDetails? Profile,
    PreferenceDetails? Preferences,
    SkillDetails? Skills,
    bool AlertsEnabled,
    bool Unsubscribed,
    IReadOnlyList<string> AlertSlots,
    IReadOnlyList<string> Roles,
    IReadOnlyList<DashboardJob> Jobs,
    bool HasMoreJobs,
    IReadOnlyList<DashboardJob> OtherJobs,
    bool HasMoreOtherJobs,
    IReadOnlyList<RecentAlert> RecentAlerts,
    BillingDetails Billing,
    ProfileLimits Limits,
    bool OnDemandPending);

/// <param name="AvailablePlans">Plan codes that can be bought monthly now. Empty while payments are not set up.</param>
/// <param name="AvailableYearlyPlans">Plan codes that can also be bought for a year, for YearlyPriceMonths months of the monthly price.</param>
/// <param name="Subscription">The paid plan that is running, or whose renewal is still open (then PeriodEnd is past), or null.</param>
/// <param name="Plans">Every active plan with its price and limits, from the plans table, cheapest first.</param>
public record BillingDetails(
    IReadOnlyList<string> AvailablePlans, SubscriptionDetails? Subscription, IReadOnlyList<PlanDetails> Plans,
    IReadOnlyList<string> AvailableYearlyPlans, int YearlyPriceMonths);

/// <summary>One row of the plans table, so the app shows the prices and limits the workers use.</summary>
/// <param name="JobsPerEmail">Null means every matching job.</param>
public record PlanDetails(string Code, string Name, int PriceInr, int AlertsPerDay, int? JobsPerEmail, bool OnDemand);

/// <param name="Plan">Plan code: pro or premium.</param>
/// <param name="Status">active, past_due or cancelled. A cancelled plan runs to the end of the paid period.</param>
/// <param name="Period">monthly or yearly, from the length of the paid period.</param>
public record SubscriptionDetails(string Plan, string Status, DateTimeOffset PeriodEnd, bool CancelAtPeriodEnd, string Period = "monthly");

/// <param name="Phone">With country code, for example +919000000000. Null if it cannot be read any more.</param>
/// <param name="PhoneCountry">Two letters. Needed because some countries share a code.</param>
/// <param name="Photo">A small picture as a data URL.</param>
public record ProfileDetails(
    string FullName, string? Phone, string PhoneCountry, bool PhoneOnWhatsApp, string City, string? LinkedinUrl, string? Photo);

/// <param name="WorkModes">remote, hybrid, onsite.</param>
public record PreferenceDetails(string PrimaryRole, string? SecondaryRole, string[] WorkModes, string[] Locations);

/// <param name="CompanyTypes">Codes from company_types.</param>
public record SkillDetails(string[] Skills, string Experience, string[] CompanyTypes, string[] DreamCompanies, string Qualification);

/// <param name="CompanyType">Code from company_types.</param>
/// <param name="Summary">The start of the description.</param>
/// <param name="Source">Where it was found: a code from job_apis.</param>
/// <param name="Matches">False for a job that does not match the preferences (any more).</param>
/// <param name="CompanyWebsite">The company's own website, from the Catalog. The app shows its logo.</param>
public record DashboardJob(
    long Id, string Title, string Company, string CompanyType, string? Location, string WorkMode, string Url,
    string? Summary, DateTimeOffset PostedAt, string Source, bool Matches, bool Saved, bool Applied,
    string? CompanyWebsite = null);

public record JobPage(IReadOnlyList<DashboardJob> Jobs, bool HasMore);

/// <param name="Slot">morning, afternoon or evening.</param>
public record RecentAlert(long Id, string Slot, DateTimeOffset SentAt, int JobCount);
