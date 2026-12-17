namespace JobAlert.Infrastructure.Jobs;

/// <summary>
/// The texts to look for in a job's location for a place the user chose. Job boards write "Bengaluru, India" and leave
/// the state out, and some still use the old name of a city, so "Karnataka" also looks for its cities and "Bengaluru"
/// also for "Bangalore". The emails and the dashboard both use this, so they show the same jobs.
/// </summary>
public static class PlaceNames
{
    /// <summary>Names of the same city. Choosing one finds all of them.</summary>
    private static readonly string[][] SameCity =
    [
        ["Bengaluru", "Bangalore"], ["Mumbai", "Bombay"], ["Gurugram", "Gurgaon"], ["Chennai", "Madras"], ["Kolkata", "Calcutta"],
        ["Mysuru", "Mysore"], ["Mangaluru", "Mangalore"], ["Hubballi", "Hubli"], ["Belagavi", "Belgaum"],
        ["Kochi", "Cochin"], ["Thiruvananthapuram", "Trivandrum"], ["Kozhikode", "Calicut"], ["Vadodara", "Baroda"],
        ["Visakhapatnam", "Vizag"], ["Puducherry", "Pondicherry"], ["Prayagraj", "Allahabad"], ["Panaji", "Panjim"],
        ["Tiruchirappalli", "Trichy"], ["Chhatrapati Sambhajinagar", "Aurangabad"], ["Ahilyanagar", "Ahmednagar"], ["Dharashiv", "Osmanabad"],
    ];

    /// <summary>
    /// The larger cities of each state. Names that are part of a place elsewhere are left out, such as Kota ("North
    /// Dakota") and Salem (Massachusetts): the search finds a text anywhere in the location.
    /// </summary>
    private static readonly Dictionary<string, string[]> CitiesOfState = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Andhra Pradesh"] = ["Visakhapatnam", "Vijayawada", "Guntur", "Tirupati", "Amaravati"],
        ["Assam"] = ["Guwahati"],
        ["Bihar"] = ["Patna"],
        ["Chhattisgarh"] = ["Raipur", "Bhilai"],
        ["Goa"] = ["Panaji"],
        ["Gujarat"] = ["Ahmedabad", "Gandhinagar", "GIFT City", "Surat", "Vadodara", "Rajkot"],
        ["Haryana"] = ["Gurugram", "Faridabad", "Panchkula", "Sonipat", "Panipat"],
        ["Himachal Pradesh"] = ["Shimla"],
        ["Jharkhand"] = ["Ranchi", "Jamshedpur"],
        ["Karnataka"] = ["Bengaluru", "Mysuru", "Mangaluru", "Hubballi", "Belagavi"],
        ["Kerala"] = ["Kochi", "Thiruvananthapuram", "Kozhikode", "Thrissur"],
        ["Madhya Pradesh"] = ["Indore", "Bhopal", "Gwalior", "Jabalpur"],
        ["Maharashtra"] = ["Mumbai", "Pune", "Nagpur", "Nashik", "Thane", "Kolhapur", "Solapur", "Chhatrapati Sambhajinagar"],
        ["Odisha"] = ["Bhubaneswar", "Cuttack", "Rourkela"],
        ["Punjab"] = ["Mohali", "Ludhiana", "Amritsar", "Jalandhar"],
        ["Rajasthan"] = ["Jaipur", "Jodhpur", "Udaipur"],
        ["Tamil Nadu"] = ["Chennai", "Coimbatore", "Madurai", "Tiruchirappalli", "Hosur", "Vellore"],
        ["Telangana"] = ["Hyderabad", "Secunderabad", "Warangal"],
        ["Uttar Pradesh"] = ["Noida", "Ghaziabad", "Lucknow", "Kanpur", "Varanasi", "Prayagraj"],
        ["Uttarakhand"] = ["Dehradun"],
        ["West Bengal"] = ["Kolkata", "Howrah", "Siliguri", "Durgapur"],

        // Not states, but also wider or narrower than what job boards write.
        ["New Delhi"] = ["Delhi"],
        ["Bengaluru Urban"] = ["Bengaluru"],
    };

    private static readonly Dictionary<string, string[]> OtherNames = SameCity
        .SelectMany(names => names.Select(name => (name, names)))
        .ToDictionary(x => x.name, x => x.names, StringComparer.OrdinalIgnoreCase);

    /// <param name="locations">As saved: "Pune, Maharashtra", or only "Karnataka" for a whole state.</param>
    /// <returns>Each text once, without blank ones. Empty when the user chose no place.</returns>
    public static List<string> For(IEnumerable<string> locations) =>
        locations
            // "Pune, Maharashtra" is searched as "Pune", because job boards write "Pune, India".
            .Select(location => location.Split(',')[0].Trim())
            .Where(place => place.Length > 0)
            .SelectMany(place => CitiesOfState.GetValueOrDefault(place, []).Prepend(place))
            .SelectMany(place => OtherNames.GetValueOrDefault(place, [place]))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
}
