using RotaryEmailForwarding.FunctionApp.Functions;
using Xunit;

namespace RotaryEmailForwarding.Tests;

public sealed class ReportingQueryTests
{
    [Fact]
    public void RepeatedQueryKeysUseLastValueWithoutThrowing()
    {
        var query = ReportingFunctions.ParseQuery("?format=json&FORMAT=tsv&since=2026-08-01T00%3A00%3A00%2B04%3A00");
        Assert.Equal("tsv", query["format"]);
        Assert.Equal("2026-08-01T00:00:00+04:00", query["since"]);
    }
}
