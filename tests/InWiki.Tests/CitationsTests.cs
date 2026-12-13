using InWiki.Core.Chat;

namespace InWiki.Tests;

public class CitationsTests
{
    [Theory]
    [InlineData("Garage B on level 3 [1].", "Garage B on level 3.")]
    [InlineData("Ten days [1][2], or more [1, 3].", "Ten days, or more.")]
    [InlineData("- Ten days [2]\n- Five more [3]", "- Ten days\n- Five more")]
    [InlineData("No citations here.", "No citations here.")]
    [InlineData("See [the handbook] for more.", "See [the handbook] for more.")]
    public void Removes_citation_numbers(string answer, string expected)
    {
        Assert.Equal(expected, Citations.Remove(answer));
    }

    // Pieces are separated by "|", as the model might send them.
    [Theory]
    [InlineData("Employees park in garage B on level 3 [1].")]
    [InlineData("Employees park in garage B on level 3 |[|1|]|.")]
    [InlineData("Employees park in garage B| on level 3| [1|].")]
    [InlineData("Employees park in garage B on level 3 [|1, |2]|.")]
    public void Removes_citations_split_across_pieces(string pieces)
    {
        var shown = Stream(pieces.Split('|'));

        Assert.Equal("Employees park in garage B on level 3.", shown);
    }

    [Fact]
    public void Shows_text_without_waiting_for_the_end()
    {
        var filter = new Citations.StreamFilter();

        Assert.Equal("Employees park", filter.Push("Employees park "));
        Assert.Equal(" in garage B", filter.Push("in garage B ["));
        Assert.Equal(".", filter.Push("1]."));
        Assert.Equal("", filter.Flush());
    }

    [Fact]
    public void Keeps_brackets_that_are_not_citations()
    {
        Assert.Equal("Fill in [your name] and the form [A-12].", Stream(["Fill in [your", " name] and the form [A-", "12]."]));
        Assert.Equal("Costs are [ to be confirmed.", Stream(["Costs are [ to be", " confirmed."]));
    }

    [Fact]
    public void Gives_back_held_text_at_the_end()
    {
        Assert.Equal("Ends with a bracket [12", Stream(["Ends with a bracket [12"]));
    }

    private static string Stream(IEnumerable<string> pieces)
    {
        var filter = new Citations.StreamFilter();
        return string.Concat(pieces.Select(filter.Push)) + filter.Flush();
    }
}
