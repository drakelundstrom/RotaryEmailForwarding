using System.Net;
using System.Globalization;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Azure.Functions.Worker.Http;
using Microsoft.Extensions.Logging;
using RotaryEmailForwarding.FunctionApp.Authorization;
using RotaryEmailForwarding.FunctionApp.Reporting;

namespace RotaryEmailForwarding.FunctionApp.Functions;

public sealed class ReportingFunctions(
    ReportingService reportingService,
    AdminAuthorizationService authorizationService,
    ILogger<ReportingFunctions> logger)
{
    [Function("GenerateSubmissionsByMonth")]
    public async Task<HttpResponseData> GenerateSubmissionsByMonth(
        [HttpTrigger(AuthorizationLevel.Anonymous, "get", Route = "generate-submissions-by-month")] HttpRequestData request,
        CancellationToken cancellationToken)
    {
        if (!authorizationService.IsAuthorized(request))
        {
            return await ErrorAsync(request, HttpStatusCode.Unauthorized, "Admin authorization is required.");
        }

        var query = ParseQuery(request.Url.Query);
        if (!TryGetDateQueryValue(query, "startDate", "start", out var startValue)
            || !TryGetDateQueryValue(query, "endDate", "end", out var endValue)
            || !DateTimeOffset.TryParse(startValue, out var start)
            || !DateTimeOffset.TryParse(endValue, out var end))
        {
            return await ErrorAsync(request, HttpStatusCode.BadRequest, "Invalid or missing startDate/endDate query parameters. Format: YYYY-MM-DD");
        }

        var buckets = await reportingService.GenerateSubmissionsByMonthAsync(start, end, cancellationToken);
        var response = request.CreateResponse(HttpStatusCode.OK);
        await response.WriteAsJsonAsync(buckets, cancellationToken);
        return response;
    }

    [Function("GetSubmissionsForDistrict")]
    public async Task<HttpResponseData> GetSubmissionsForDistrict(
        [HttpTrigger(AuthorizationLevel.Anonymous, "get", Route = "submissions/district/{districtName}")] HttpRequestData request,
        string districtName,
        CancellationToken cancellationToken)
    {
        if (!authorizationService.IsAuthorized(request))
        {
            return await ErrorAsync(request, HttpStatusCode.Unauthorized, "Admin authorization is required.");
        }

        var since = DateTimeOffset.UtcNow.AddYears(-1);
        var query = ParseQuery(request.Url.Query);
        if (query.TryGetValue("since", out var sinceValue)
            && !DateTimeOffset.TryParse(sinceValue, CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out since))
        {
            return await ErrorAsync(request, HttpStatusCode.BadRequest,
                "Invalid since query parameter. Use YYYY-MM-DD or an ISO 8601 timestamp.");
        }

        var format = query.GetValueOrDefault("format", "json");
        if (!string.Equals(format, "json", StringComparison.OrdinalIgnoreCase)
            && !string.Equals(format, "tsv", StringComparison.OrdinalIgnoreCase))
        {
            return await ErrorAsync(request, HttpStatusCode.BadRequest, "Invalid format. Use json or tsv.");
        }

        var submissions = await reportingService.GetSubmissionsByDistrictAsync(districtName, since, cancellationToken);
        var response = request.CreateResponse(HttpStatusCode.OK);
        if (string.Equals(format, "tsv", StringComparison.OrdinalIgnoreCase))
        {
            response.Headers.Add("Content-Type", "text/tab-separated-values; charset=utf-8");
            response.Headers.Add("Content-Disposition", "attachment; filename=\"district-submissions.tsv\"");
            await response.WriteStringAsync(DistrictSubmissionExport.ToTsv(submissions), cancellationToken);
            return response;
        }

        await response.WriteAsJsonAsync(submissions, cancellationToken);
        return response;
    }

    [Function("GenerateInterestFormsPerDistrictPerQuarter")]
    public async Task<HttpResponseData> GenerateInterestFormsPerDistrictPerQuarter(
        [HttpTrigger(AuthorizationLevel.Anonymous, "get", Route = "interest-forms-per-district-per-quarter")] HttpRequestData request,
        CancellationToken cancellationToken)
    {
        if (!authorizationService.IsAuthorized(request))
        {
            return await ErrorAsync(request, HttpStatusCode.Unauthorized, "Admin authorization is required.");
        }

        var markdown = await reportingService.GenerateInterestFormsByDistrictQuarterMarkdownAsync(
            DateTimeOffset.UtcNow,
            cancellationToken);

        var response = request.CreateResponse(HttpStatusCode.OK);
        response.Headers.Add("Content-Type", "text/markdown; charset=utf-8");
        await response.WriteStringAsync(markdown, cancellationToken);
        return response;
    }

    [Function("GenerateSentInterestFormsPerDistrictPerMonth")]
    public async Task<HttpResponseData> GenerateSentInterestFormsPerDistrictPerMonth(
        [HttpTrigger(AuthorizationLevel.Anonymous, "get", Route = "interest-forms-sent-per-district-per-month")] HttpRequestData request,
        CancellationToken cancellationToken)
    {
        if (!authorizationService.IsAuthorized(request))
        {
            return await ErrorAsync(request, HttpStatusCode.Unauthorized, "Admin authorization is required.");
        }

        var markdown = await reportingService.GenerateSentInterestFormsByDistrictMonthMarkdownAsync(
            DateTimeOffset.UtcNow,
            cancellationToken);

        var response = request.CreateResponse(HttpStatusCode.OK);
        response.Headers.Add("Content-Type", "text/markdown; charset=utf-8");
        await response.WriteStringAsync(markdown, cancellationToken);
        return response;
    }

    private async Task<HttpResponseData> ErrorAsync(HttpRequestData request, HttpStatusCode status, string message)
    {
        logger.LogError(
            "HTTP request completed with a non-success response. Path: {Path}, StatusCode: {StatusCode}, Error: {Error}",
            request.Url.AbsolutePath,
            (int)status,
            message);
        var response = request.CreateResponse(status);
        await response.WriteAsJsonAsync(new { error = message });
        return response;
    }

    internal static IReadOnlyDictionary<string, string> ParseQuery(string query)
    {
        return query
            .TrimStart('?')
            .Split('&', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(part => part.Split('=', 2))
            .Where(parts => parts.Length == 2)
            .GroupBy(parts => Uri.UnescapeDataString(parts[0]), StringComparer.OrdinalIgnoreCase)
            .ToDictionary(
                group => group.Key,
                group => Uri.UnescapeDataString(group.Last()[1]),
                StringComparer.OrdinalIgnoreCase);
    }

    private static bool TryGetDateQueryValue(
        IReadOnlyDictionary<string, string> query,
        string primaryName,
        string compatibilityName,
        out string value)
    {
        return query.TryGetValue(primaryName, out value!)
            || query.TryGetValue(compatibilityName, out value!);
    }
}
