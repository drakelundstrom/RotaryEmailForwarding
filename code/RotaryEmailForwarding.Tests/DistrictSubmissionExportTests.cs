using RotaryEmailForwarding.FunctionApp.Models;
using RotaryEmailForwarding.FunctionApp.Reporting;
using Xunit;

namespace RotaryEmailForwarding.Tests;

public sealed class DistrictSubmissionExportTests
{
    [Fact]
    public void TsvPreservesBusinessFieldsAndExcludesInternalDetails()
    {
        var submission = new NormalizedInterestFormSubmission
        {
            Id = "internal-id", ReceivedOnUtc = DateTimeOffset.Parse("2026-08-01T01:30:00-04:00"),
            Name = "Jordan", SubmissionType = "Parent", Age = "16", ParentEnteredAge = "15",
            School = "Student school", ParentEnteredSchool = "Parent school",
            StudentEmail = "student@example.com", ParentEmail = "parent@example.com",
            StudentPhone = "555-0100", ParentPhone = "555-0101", ContactEmail = "other@example.com",
            ContactPhone = "555-0102", CountryOfResidence = "usa", State = "Ohio", City = "Cleveland",
            Zipcode = "01234", OptionalSubmissionQuestion = "Question\twith\r\nnewlines",
            Errors = ["private-error"], CorrelationId = "private-correlation"
        };
        var rows = DistrictSubmissionExport.ToTsv([submission, submission with
        {
            Id = "newer", Name = "Newer", ReceivedOnUtc = submission.ReceivedOnUtc.AddDays(1)
        }]).Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(3, rows.Length);
        Assert.Contains("Newer", rows[1]);
        Assert.Equal(new[] { "2026-08-01 05:30", "Parent", "Jordan", "16", "15", "Student school",
            "Parent school", "student@example.com", "555-0100", "parent@example.com", "555-0101",
            "other@example.com", "555-0102", "usa", "Ohio", "Cleveland", "01234", "Question with  newlines" },
            rows[2].Split('\t'));
        Assert.DoesNotContain("private-", string.Join("", rows));
        Assert.DoesNotContain("internal-id", string.Join("", rows));
        Assert.Equal(18, rows[0].Split('\t').Length);
    }

    [Theory]
    [InlineData("=SUM(1,2)")]
    [InlineData("+12345")]
    [InlineData("-12345")]
    [InlineData("@SUM(1,2)")]
    [InlineData("\"quoted")]
    public void TsvTreatsFormulaPrefixesAsText(string name)
    {
        var tsv = DistrictSubmissionExport.ToTsv([new NormalizedInterestFormSubmission
        {
            Id = "1", ReceivedOnUtc = DateTimeOffset.UtcNow, Name = " \t" + name
        }]);
        Assert.Contains("\t'" + name + "\t", tsv);
    }

    [Fact]
    public void EmptyTsvHasOnlyColumnHeaders()
    {
        Assert.Single(DistrictSubmissionExport.ToTsv([]).Split("\r\n", StringSplitOptions.RemoveEmptyEntries));
    }
}
