using System.Text.RegularExpressions;
using JobAlert.Infrastructure.Jobs;

namespace JobAlert.Workers.Tests;

public class PlaceNamesTests
{
    private static bool Finds(string chosen, string jobLocation) =>
        PlaceNames.For([chosen]).Any(text => jobLocation.Contains(text, StringComparison.OrdinalIgnoreCase));

    // What a user can choose, and how job boards write the place.
    [Theory]
    [InlineData("Karnataka", "Bengaluru, India", true)]
    [InlineData("Karnataka", "Bangalore", true)]
    [InlineData("karnataka", "Remote - Karnataka", true)]
    [InlineData("Karnataka", "Hyderabad, India", false)]
    [InlineData("Maharashtra", "Pune, India", true)]
    [InlineData("Haryana", "Gurgaon, India", true)]
    [InlineData("Bengaluru, Bengaluru Urban, Karnataka", "Bangalore, India", true)]
    [InlineData("Bangalore", "Bengaluru, India", true)]
    [InlineData("Bengaluru, Bengaluru Urban, Karnataka", "Mysuru, India", false)] // a city is not its whole state
    [InlineData("Gurugram, Haryana", "Gurgaon, India", true)]
    [InlineData("New Delhi, Delhi", "Delhi NCR", true)]
    [InlineData("Pune, Maharashtra", "PUNE, India", true)]
    [InlineData("Pune, Maharashtra", "Mumbai, India", false)]
    [InlineData("Rajasthan", "Fargo, North Dakota", false)]
    [InlineData("Tamil Nadu", "Salem, MA", false)]
    public void Finds_a_place_by_the_names_job_boards_use(string chosen, string jobLocation, bool found) =>
        Assert.Equal(found, Finds(chosen, jobLocation));

    [Fact]
    public void Blank_places_are_left_out_and_no_place_means_no_filter()
    {
        Assert.Empty(PlaceNames.For([]));
        Assert.Empty(PlaceNames.For([" ", ", Maharashtra"]));
        Assert.Equal(["Pune"], PlaceNames.For(["Pune, Maharashtra", "pune"]));
    }

    [Theory]
    [InlineData("Backend Intern", true)]
    [InlineData("INTERN, Platform", true)]
    [InlineData("International Sales Engineer", false)]
    [InlineData("Internal Tools Engineer", false)]
    [InlineData("C++ Developer", true)]
    [InlineData("Senior C# Engineer (C#)", false)]
    public void Excluded_words_are_whole_words(string title, bool excluded) =>
        Assert.Equal(excluded, Regex.IsMatch(title, ExcludedWords.Pattern(["intern", " ", "C++"])!, RegexOptions.IgnoreCase));

    [Fact]
    public void Without_words_nothing_is_excluded() => Assert.Null(ExcludedWords.Pattern([" ", ""]));
}
