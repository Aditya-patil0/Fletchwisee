using System.Text.RegularExpressions;

namespace JobAlert.Infrastructure.Jobs;

/// <summary>
/// Reads from a remote job's location where the work may be done from: "Remote - US" is only for people in the United
/// States, "Remote" for everyone. Like <see cref="WorkModeClassifier"/> it is a heuristic, because Greenhouse has no
/// field for it. The result is stored in jobs.remote_countries, so the emails and the dashboard use the same answer.
/// </summary>
public static partial class RemoteRegions
{
    /// <summary>A place that is named but not known here ("Remote - Bermuda"). No user has this country.</summary>
    public const string Unknown = "ZZ";

    /// <summary>The country of a user who gave none. The same default as the dashboard uses for the phone number.</summary>
    public const string DefaultCountry = "IN";

    private const RegexOptions Words = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled;

    private static readonly string[] Asia = ["IN", "SG", "JP", "KR", "MY", "ID", "PH", "TH", "VN", "PK", "BD", "LK", "NP"];
    private static readonly string[] Europe = ["GB", "DE", "FR", "NL", "IE", "CH", "SE", "ES", "IT", "PL", "PT", "NO", "DK", "FI"];

    /// <summary>
    /// Every country the phone field offers (COUNTRY_DIAL_CODES in the frontend), with the names job boards use, and
    /// the regions. Short codes are matched in capitals only, so "us" in a sentence is not the United States.
    /// </summary>
    private static readonly (string[] Countries, Regex Names)[] Places =
    [
        (["IN"], Names("india|bengaluru|bangalore|hyderabad|mumbai|pune|delhi|gurugram|gurgaon|noida|chennai|kolkata|ahmedabad|kochi|jaipur|indore"
            + "|karnataka|telangana|maharashtra|tamil nadu|haryana|uttar pradesh|west bengal|gujarat|kerala")),
        (["US"], Names("united states|alabama|alaska|arizona|arkansas|california|colorado|connecticut|delaware|florida|georgia|hawaii|idaho"
            + "|illinois|indiana|iowa|kansas|kentucky|louisiana|maine|maryland|massachusetts|michigan|minnesota|mississippi|missouri|montana|nebraska"
            + "|nevada|new hampshire|new jersey|new mexico|new york|north carolina|north dakota|ohio|oklahoma|oregon|pennsylvania|rhode island"
            + "|south carolina|south dakota|tennessee|texas|utah|vermont|virginia|washington|wisconsin|wyoming"
            + "|san francisco|sf bay area|seattle|chicago|austin|dallas|houston|atlanta|boston|denver|los angeles")),
        (["US"], Codes("US|USA|U\\.S|NYC|SF")),
        (["GB"], Names("united kingdom|england|scotland|wales|great britain|london")), (["GB"], Codes("UK|GB")),
        (["AE"], Names("united arab emirates|dubai|abu dhabi")), (["AE"], Codes("UAE")),
        (["CA"], Names("canada|ontario|quebec|alberta|british columbia|toronto|vancouver|montreal|calgary|edmonton")),
        (["SG"], Names("singapore")), (["AU"], Names("australia|sydney|melbourne")), (["NZ"], Names("new zealand")),
        (["DE"], Names("germany|berlin|munich")), (["FR"], Names("france|paris")), (["NL"], Names("netherlands|amsterdam")),
        (["IE"], Names("ireland|dublin")), (["CH"], Names("switzerland|zurich")), (["SE"], Names("sweden|stockholm")),
        (["ES"], Names("spain|madrid|barcelona")), (["IT"], Names("italy|milan")), (["PL"], Names("poland|warsaw|krakow")),
        (["PT"], Names("portugal|lisbon")), (["NO"], Names("norway|oslo")), (["DK"], Names("denmark|copenhagen")),
        (["FI"], Names("finland|helsinki")), (["IL"], Names("israel|tel aviv")), (["TR"], Names("turkey|türkiye|istanbul")),
        (["JP"], Names("japan|tokyo")), (["KR"], Names("south korea|korea|seoul")), (["MY"], Names("malaysia|kuala lumpur")),
        (["ID"], Names("indonesia|jakarta")), (["PH"], Names("philippines|manila")), (["TH"], Names("thailand|bangkok")),
        (["VN"], Names("vietnam|hanoi")), (["PK"], Names("pakistan")), (["BD"], Names("bangladesh")), (["LK"], Names("sri lanka")),
        (["NP"], Names("nepal")), (["SA"], Names("saudi arabia|riyadh")), (["SA"], Codes("KSA")), (["QA"], Names("qatar|doha")),
        (["ZA"], Names("south africa|cape town")), (["NG"], Names("nigeria|lagos")), (["KE"], Names("kenya|nairobi")),
        (["BR"], Names("brazil|brasil|sao paulo|são paulo")), (["MX"], Names("mexico|méxico")),

        ([.. Asia, "AU", "NZ"], Names("apac|asia pacific|asia-pacific")), (Asia, Names("asia")),
        ([.. Europe, "AE", "SA", "QA", "IL", "TR", "ZA", "NG", "KE"], Names("emea")), (Europe, Names("europe|european union")), (Europe, Codes("EU")),
        (["AE", "SA", "QA", "IL", "TR"], Names("middle east")), (["ZA", "NG", "KE"], Names("africa")),
        (["US", "CA", "MX", "BR"], Names("americas")), (["US", "CA", "MX"], Names("north america")),
        (["BR", "MX"], Names("latam|latin america")), (["BR"], Names("south america")),
    ];

    /// <summary>
    /// American states, read in locations only: in a title "MS" or "PA" mean something else. "IN" is left out, because
    /// it is Indiana on one board and India on the next.
    /// </summary>
    private static readonly Regex StateCodes = Codes("AL|AK|AZ|AR|CA|CO|CT|DC|DE|FL|GA|IA|ID|IL|KS|KY|LA|MA|MD|ME|MI|MN|MO|MS|MT"
        + "|NC|ND|NE|NH|NJ|NM|NV|NY|OH|OK|OR|PA|RI|SC|SD|TN|TX|UT|VA|VT|WA|WI|WV|WY");

    /// <summary>
    /// The countries (two letters, capitals) a remote job can be done from. Empty for a job that is open to everyone,
    /// and for one that is not remote.
    /// </summary>
    public static string[] For(string workMode, string? location, string? title)
    {
        if (workMode != "remote") return [];
        location ??= "";

        var found = Find(location);
        if (StateCodes.IsMatch(location) && !found.Contains("US")) found.Add("US");
        if (found.Count > 0) return [.. found];

        // "Remote, or our office" names no place, so the title may: "Support Engineer (US Remote)".
        return PlaceNameLeft(location) ? [Unknown] : [.. Find(title ?? "")];
    }

    private static List<string> Find(string text)
    {
        var found = new List<string>();
        // Single countries first. Each name is taken out once it is read, so "South Africa" is not all of Africa and
        // "New Mexico" is not Mexico.
        foreach (var (countries, names) in Places.OrderBy(p => p.Countries.Length > 1))
        {
            if (!names.IsMatch(text)) continue;
            found.AddRange(countries.Except(found));
            text = names.Replace(text, " ");
        }
        return found;
    }

    private static bool PlaceNameLeft(string location) => NoPlace().Replace(location, "").Any(char.IsLetter);

    private static Regex Names(string names) => new($@"(?<!\w)(?:{names})(?!\w)", Words);

    private static Regex Codes(string codes) => new($@"(?<!\w)(?:{codes})(?!\w)", RegexOptions.CultureInvariant | RegexOptions.Compiled);

    [GeneratedRegex(@"\b(remote|remotely|anywhere|worldwide|global|globally|international|work|working|from|home|wfh|fully|full|time|only|first|"
        + @"friendly|flexible|distributed|virtual|telecommute|location|locations|any|all|multiple|various|(?-i:in)|the|within|or|and|of|a|an|our|"
        + @"world|based|office|offices|hq|headquarters|optional|possible|ok|n|tbd)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex NoPlace();
}
