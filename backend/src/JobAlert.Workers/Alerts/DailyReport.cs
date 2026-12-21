using System.Globalization;
using JobAlert.Workers.Send;

namespace JobAlert.Workers.Alerts;

/// <summary>The newest fetch run of a slot.</summary>
public sealed record ReportRun(string Status, int JobsSeen, int JobsNew, int CompaniesFailed, int CompaniesTotal);

/// <summary>How many emails of a slot were sent, wait, failed, and bounced or were marked as spam.</summary>
public sealed record ReportEmails(int Sent, int Waiting, int Failed, int Bounced);

/// <param name="Slot">morning, afternoon or evening.</param>
/// <param name="Run">Null if the fetch did not run today.</param>
public sealed record ReportSlot(string Slot, TimeOnly Time, ReportRun? Run, ReportEmails Emails);

/// <summary>An alert the admins got today.</summary>
/// <param name="MissedSlot">The slot, if the alert said that its fetch did not run. Such an alert may be settled by now.</param>
public sealed record ReportAlert(string Subject, TimeOnly At, string? MissedSlot = null);

/// <summary>
/// The daily report to the admins. <see cref="HealthMonitor"/> reads the numbers; this decides what counts as a problem
/// and writes the subject, the HTML and the plain text.
/// </summary>
/// <param name="OnDemand">Null if nobody asked for an email today.</param>
/// <param name="JobsNew">New jobs of all fetch runs today.</param>
public sealed record DailyReport(
    DateOnly Day, IReadOnlyList<ReportSlot> Slots, ReportEmails? OnDemand, IReadOnlyList<ReportAlert> Alerts,
    int FailedSchedules, int FailingCompanies, int ApiErrors, int NewUsers, int Payments, int JobsNew)
{
    private static readonly CultureInfo Culture = CultureInfo.InvariantCulture;

    public (string Subject, string Html, string Text) Compose(string? adminPage)
    {
        const string allGood = "Every fetch ran and no email failed.";
        var problems = Problems();
        var date = Day.ToString("d MMM", Culture);
        var subject = problems.Count == 0
            ? $"Daily report for {date}: all clear"
            : $"Daily report for {date}: {Count(problems.Count, "problem")}, {string.Join(", ", problems.Select(p => p.Short))}";

        var mail = new NoticeEmail(subject, problems.Count == 0 ? allGood : problems[0].Sentence, "ADMIN");
        var kicker = "Daily report, " + Day.ToString("dddd d MMMM", Culture);
        if (problems.Count == 0)
            mail.Headline(NoticeTone.Good, kicker, "All clear today", allGood);
        else
            mail.Headline(NoticeTone.Bad, kicker, $"{Count(problems.Count, "problem")} today", problems.Select(p => p.Sentence).ToArray());

        mail.Stats((Number(NewUsers), "New users"), (Number(Slots.Sum(s => s.Emails.Sent) + (OnDemand?.Sent ?? 0)), "Emails"),
            (Number(JobsNew), "New jobs"), (Number(Payments), "Payments"));

        mail.Heading("Today's alerts");
        foreach (var slot in Slots)
        {
            var (tone, status) = StatusOf(slot.Run);
            mail.Status(Capital(slot.Slot), slot.Time.ToString("HH:mm", Culture), tone, status, FetchLine(slot.Run), EmailLine(slot.Emails));
        }
        if (OnDemand is { } asked)
        {
            const string about = "Emails that Premium users asked for themselves.";
            var bad = asked.Failed + asked.Bounced > 0;
            // The status says how many were sent, so a line about the emails is only needed for the others.
            mail.Status("On demand", "", bad ? NoticeTone.Bad : NoticeTone.Good, $"{Number(asked.Sent)} sent",
                bad || asked.Waiting > 0 ? [about, EmailLine(asked)] : [about]);
        }

        mail.Heading("System health").Rows(
        [
            Zero("Alert times that failed", FailedSchedules),
            Zero("Companies that cannot be fetched", FailingCompanies),
            Zero("Server errors", ApiErrors) with { Note = "Today, since the last restart" },
        ]);
        if (Alerts.Count > 0)
            mail.Heading("Problems emailed to you today").Rows(Alerts.Select(a =>
            {
                var (state, tone) = StateOf(a);
                return new NoticeRow(a.Subject, state, Tone: tone);
            }));
        mail.Button("Open admin health page", adminPage).Footer("You get this because you are an admin of Fletchwisee.");
        return (subject, mail.ToHtml(), Text(adminPage));
    }

    /// <summary>What needs a look, short for the subject and as a sentence. An alert about a fetch that ran later is settled.</summary>
    private List<(string Short, string Sentence)> Problems()
    {
        var problems = new List<(string, string)>();
        foreach (var (slot, _, run, _) in Slots)
        {
            if (run is null) problems.Add(($"{slot} fetch did not run", $"The {slot} fetch did not run, so users got no {slot} alert."));
            else if (run.Status == "failed") problems.Add(($"{slot} fetch failed", $"The {slot} fetch failed, so users got no {slot} alert."));
            else if (run.Status == "running") problems.Add(($"{slot} fetch running", $"The {slot} fetch has not finished."));
        }
        var emails = Slots.Sum(s => s.Emails.Failed + s.Emails.Bounced) + (OnDemand is { } asked ? asked.Failed + asked.Bounced : 0);
        if (emails > 0) problems.Add(($"{Count(emails, "email")} failed", $"{Count(emails, "email")} failed, bounced or went to spam."));
        var others = Alerts.Count(a => a.MissedSlot is null);
        if (others > 0) problems.Add((Count(others, "other alert"), $"{Count(others, "other alert")} during the day, listed below."));
        return problems;
    }

    private (string State, NoticeTone Tone) StateOf(ReportAlert alert)
    {
        if (alert.MissedSlot is null) return ("at " + alert.At.ToString("HH:mm", Culture), NoticeTone.Warning);
        return Slots.FirstOrDefault(s => s.Slot == alert.MissedSlot)?.Run?.Status is "success" or "partial"
            ? ("Ran later", NoticeTone.Good)
            : ("Still open", NoticeTone.Bad);
    }

    private static (NoticeTone Tone, string Status) StatusOf(ReportRun? run) => run?.Status switch
    {
        null => (NoticeTone.Bad, "Did not run"),
        "success" => (NoticeTone.Good, "Success"),
        "partial" => (NoticeTone.Warning, "Partly"),
        "running" => (NoticeTone.Warning, "Not finished"),
        _ => (NoticeTone.Bad, "Failed"),
    };

    private static string FetchLine(ReportRun? run)
    {
        if (run is null) return "No jobs were fetched.";
        var jobs = run.JobsNew == 0 ? "No new jobs" : Count(run.JobsNew, "new job");
        // No companies: the Greenhouse boards are switched off, and the jobs came from the job APIs.
        var from = run.CompaniesTotal == 0 ? "" : $", from {Number(run.CompaniesTotal)} {(run.CompaniesTotal == 1 ? "company" : "companies")}";
        var line = $"{jobs} in {Number(run.JobsSeen)} checked{from}.";
        return run.CompaniesFailed == 0 ? line : $"{line} {Number(run.CompaniesFailed)} of them failed.";
    }

    /// <summary>Only what there is, so that a failure stands out.</summary>
    private static string EmailLine(ReportEmails e)
    {
        var parts = new List<string> { e.Sent == 0 ? "No emails sent" : $"{Count(e.Sent, "email")} sent" };
        if (e.Waiting > 0) parts.Add($"{Number(e.Waiting)} waiting");
        if (e.Failed > 0) parts.Add($"{Number(e.Failed)} failed");
        if (e.Bounced > 0) parts.Add($"{Number(e.Bounced)} bounced or marked as spam");
        return string.Join(", ", parts);
    }

    private static NoticeRow Zero(string label, int count) =>
        new(label, Number(count), Tone: count == 0 ? NoticeTone.Good : NoticeTone.Bad);

    private string Text(string? adminPage)
    {
        var lines = new List<string>();
        foreach (var slot in Slots)
        {
            lines.Add($"{Capital(slot.Slot)} ({slot.Time.ToString("HH:mm", Culture)}): {StatusOf(slot.Run).Status}. {FetchLine(slot.Run)}");
            lines.Add("    " + EmailLine(slot.Emails));
        }
        if (OnDemand is { } asked) lines.Add("On demand: " + EmailLine(asked));
        lines.Add("");
        lines.Add($"Alert times that failed: {FailedSchedules}. Companies that cannot be fetched: {FailingCompanies}.");
        lines.Add($"Server errors today, since the last restart: {ApiErrors}.");
        lines.Add($"New users: {NewUsers}. Payments: {Payments}.");
        if (Alerts.Count > 0)
        {
            lines.Add("");
            lines.Add("Problems emailed to you today:");
            lines.AddRange(Alerts.Select(a => $"- {a.Subject} ({StateOf(a).State})"));
        }
        if (adminPage is not null) lines.AddRange(["", $"Details: {adminPage}"]);
        return string.Join("\n", lines) + "\n";
    }

    private static string Number(int count) => count.ToString("N0", Culture);

    private static string Count(int count, string thing) => $"{Number(count)} {thing}{(count == 1 ? "" : "s")}";

    private static string Capital(string text) => char.ToUpperInvariant(text[0]) + text[1..];
}
