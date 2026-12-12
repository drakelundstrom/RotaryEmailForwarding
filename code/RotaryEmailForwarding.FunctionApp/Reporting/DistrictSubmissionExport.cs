using System.Globalization;
using System.Text;
using RotaryEmailForwarding.FunctionApp.Models;

namespace RotaryEmailForwarding.FunctionApp.Reporting;

public static class DistrictSubmissionExport
{
    public static string ToTsv(IReadOnlyList<NormalizedInterestFormSubmission> submissions)
    {
        var result = new StringBuilder();
        result.Append("Received (UTC)\tSubmitted by\tName\tAge (student entered)\tAge (parent entered)\tSchool (student entered)\tSchool (parent entered)\tStudent email\tStudent phone\tParent email\tParent phone\tOther contact email\tOther contact phone\tCountry\tState / Province\tCity\tPostal code\tQuestion\r\n");
        foreach (var submission in submissions.OrderByDescending(s => s.ReceivedOnUtc))
        {
            string?[] cells =
            [
                submission.ReceivedOnUtc.ToUniversalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture),
                submission.SubmissionType, submission.Name, submission.Age, submission.ParentEnteredAge,
                submission.School, submission.ParentEnteredSchool, submission.StudentEmail,
                submission.StudentPhone, submission.ParentEmail, submission.ParentPhone,
                submission.ContactEmail, submission.ContactPhone, submission.CountryOfResidence,
                submission.State, submission.City, submission.Zipcode, submission.OptionalSubmissionQuestion
            ];
            result.AppendJoin('\t', cells.Select(Cell)).Append("\r\n");
        }

        return result.ToString();
    }

    private static string Cell(string? value)
    {
        // Keep pasted text within one Excel cell and prevent user input becoming a formula.
        var text = (value ?? string.Empty).Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ').Trim();
        return text.Length > 0 && (text[0] is '=' or '+' or '-' or '@' or '"')
            ? "'" + text
            : text;
    }
}
