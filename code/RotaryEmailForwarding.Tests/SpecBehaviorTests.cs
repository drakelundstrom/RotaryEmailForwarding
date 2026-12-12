using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using MimeKit;
using Newtonsoft.Json;
using RotaryEmailForwarding.FunctionApp.Configuration;
using RotaryEmailForwarding.FunctionApp.Domain;
using RotaryEmailForwarding.FunctionApp.Email;
using RotaryEmailForwarding.FunctionApp.Models;
using RotaryEmailForwarding.FunctionApp.Reporting;
using RotaryEmailForwarding.FunctionApp.Routing;
using RotaryEmailForwarding.FunctionApp.Retry;
using RotaryEmailForwarding.FunctionApp.Services;
using RotaryEmailForwarding.FunctionApp.Storage;
using RotaryEmailForwarding.FunctionApp.Workflow;
using Xunit;

namespace RotaryEmailForwarding.Tests;

public sealed class SpecBehaviorTests
{
    private static readonly DateTimeOffset Now = new(2026, 7, 5, 15, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Workflow_RoutesDistrictSubmissionAndSetsSentOnlyAfterAllEmailSucceeds()
    {
        var repository = new InMemoryApplicationRepository();
        await repository.UpsertDistrictContactsAsync(
            [
                new ContactsForDistrict
                {
                    Country = "usa",
                    District = "District 6630",
                    EmailAddresses = ["rep@example.com"],
                    ZipCodes = ["44102"]
                }
            ],
            CancellationToken.None);

        var sender = new FakeEmailSender();
        var workflow = BuildWorkflow(repository, sender);
        var result = await workflow.ProcessAsync(
            new InterestFormSubmissionRequest
            {
                SubmissionType = "Student",
                Name = "Jordan Example",
                Age = "16",
                ParentEnteredAge = "15",
                School = "Cleveland High School",
                ParentEnteredSchool = "Lakewood High School",
                StudentEmail = "jordan@example.com",
                StudentPhone = "555-0100",
                ParentEmail = "parent@example.com",
                ParentPhone = "555-0101",
                ContactEmail = "generic@example.com",
                ContactPhone = "555-0102",
                CountryOfResidence = "United States",
                State = "Ohio",
                City = "Cleveland",
                Zipcode = "44102-1234",
                SubmissionQuestion = "Can I choose a country?"
            },
            "corr-1",
            CancellationToken.None);

        Assert.Equal(EmailDeliveryStatus.Sent, result.Submission.EmailDeliveryStatus);
        Assert.NotNull(result.Submission.SentOnUtc);
        Assert.Equal(["District 6630"], result.Submission.RoutedDistricts);
        var message = Assert.Single(sender.SentMessages);
        Assert.Equal(
            ["rep@example.com", "jordan@example.com", "parent@example.com"],
            message.Recipients);
        Assert.True(message.IsBodyHtml);
        Assert.Contains("<p>Hello Jordan Example,</p>", message.Body);
        Assert.Contains("<p><strong><u>For the submitting student:</u></strong></p>", message.Body);
        Assert.Contains(
            "Thank you for reaching out to learn more about the Study Abroad Scholarships offered as part of Rotary Youth Exchange.",
            message.Body);
        const string districtReplyParagraph = "<p>Your local Rotary Youth Exchange representatives from District 6630 have been added to this email. They should reply within 2 weeks with information about how the program works in your area.</p>";
        const string replyAllParagraph = "<p>To make sure everyone sees your message, choose <strong>&ldquo;Reply all&rdquo;</strong> when you ask your questions.</p>";
        Assert.Contains(districtReplyParagraph, message.Body);
        Assert.Contains(replyAllParagraph, message.Body);
        Assert.True(
            message.Body.IndexOf(districtReplyParagraph, StringComparison.Ordinal) <
            message.Body.IndexOf(replyAllParagraph, StringComparison.Ordinal));
        Assert.Contains("<p><strong><u>For the Rotary representative:</u></strong></p>", message.Body);
        Assert.Contains("operator@example.com", message.Body);
        Assert.Contains("<strong>Who are you?:</strong> Student", message.Body);
        Assert.Contains("<strong>Name:</strong> Jordan Example", message.Body);
        Assert.Contains("<strong>Current age (years):</strong> 16", message.Body);
        Assert.Contains("<strong>Current age of your student (years):</strong> 15", message.Body);
        Assert.Contains("<strong>What high school do or will you attend?:</strong> Cleveland High School", message.Body);
        Assert.Contains("<strong>What high school does or will your student attend?:</strong> Lakewood High School", message.Body);
        Assert.Contains("<strong>Student's email:</strong> jordan@example.com", message.Body);
        Assert.Contains("<strong>Student's phone number:</strong> 555-0100", message.Body);
        Assert.Contains("<strong>Parent's email:</strong> parent@example.com", message.Body);
        Assert.Contains("<strong>Parent's phone number:</strong> 555-0101", message.Body);
        Assert.Contains("<strong>Contact email:</strong> generic@example.com", message.Body);
        Assert.Contains("<strong>Contact phone number:</strong> 555-0102", message.Body);
        Assert.Contains("<strong>Country of residence:</strong> USA", message.Body);
        Assert.Contains("<strong>State or province:</strong> Ohio", message.Body);
        Assert.Contains("<strong>City:</strong> Cleveland", message.Body);
        Assert.Contains("<strong>Zip code or first 3 of CDN postal code:</strong> 44102", message.Body);
        Assert.Contains("<strong>Question:</strong> Can I choose a country?", message.Body);
    }

    [Fact]
    public async Task Workflow_UsesDistrict6600StudentTemplateForSingleDistrictMatch()
    {
        var repository = new InMemoryApplicationRepository();
        await repository.UpsertDistrictContactsAsync(
            [
                new ContactsForDistrict
                {
                    Country = "usa",
                    District = "District 6600",
                    EmailAddresses = ["district6600@example.com"],
                    ZipCodes = ["44870"]
                }
            ],
            CancellationToken.None);

        var sender = new FakeEmailSender();
        var workflow = BuildWorkflow(repository, sender);
        await workflow.ProcessAsync(
            new InterestFormSubmissionRequest
            {
                SubmissionType = "Student",
                Name = "Jordan Rivera",
                Age = "16",
                School = "Sandusky High School",
                StudentEmail = "jordan@example.com",
                StudentPhone = "555-0100",
                ParentEmail = "parent@example.com",
                ParentPhone = "555-0101",
                CountryOfResidence = "United States",
                State = "Ohio",
                City = "Sandusky",
                Zipcode = "44870",
                SubmissionQuestion = "Can I choose a country?"
            },
            "corr-district-6600-student",
            CancellationToken.None);

        var message = Assert.Single(sender.SentMessages);
        Assert.Equal(
            ["district6600@example.com", "jordan@example.com", "parent@example.com"],
            message.Recipients);
        Assert.Equal("Rotary Youth Exchange interest from Jordan Rivera", message.Subject);
        Assert.Contains("<p>Hi Jordan Rivera,</p>", message.Body);
        Assert.Contains("<p><strong><u>For the District 6600 Rotary representative:</u></strong></p>", message.Body);
        Assert.Contains("<p>For reference, here is the information submitted:</p>", message.Body);
        Assert.Contains("<strong>Who are you?:</strong> Student", message.Body);
        Assert.Contains("<strong>Name:</strong> Jordan Rivera", message.Body);
        Assert.Contains("<strong>Current age (years):</strong> 16", message.Body);
        Assert.Contains("<strong>What high school do or will you attend?:</strong> Sandusky High School", message.Body);
        Assert.Contains("<strong>Question:</strong> Can I choose a country?", message.Body);
        Assert.Contains("<p><strong><u>For the submitting student and family:</u></strong></p>", message.Body);
        Assert.Contains("<strong>The Study Abroad Scholarship Program</strong>", message.Body);
        Assert.Contains("<strong>August 2027–June/July 2028</strong>", message.Body);
        Assert.Contains("Talk to your parents and complete the <strong>first page of an application</strong>", message.Body);
        Assert.Contains("<strong>District 6600</strong>", message.Body);
        Assert.Contains("https://yehub.net/OER-obapp", message.Body);
        Assert.Contains("https://yehub.net/OER-stapp", message.Body);
        Assert.Contains("https://rotarydistrict6600.org/rye/", message.Body);
        Assert.True(
            message.Body.IndexOf("For the District 6600 Rotary representative:", StringComparison.Ordinal) <
            message.Body.IndexOf("The Study Abroad Scholarship Program", StringComparison.Ordinal));
    }

    [Fact]
    public void EmailTemplate_UsesDistrict6600ParentWordingAndEncodesName()
    {
        var configuration = new AppConfiguration { OperatorEmail = "operator@example.com" };
        var submission = SubmissionNormalizer.Normalize(
            new InterestFormSubmissionRequest
            {
                SubmissionType = "Parent",
                Name = "Pat <Parent>",
                ParentEmail = "parent@example.com",
                CountryOfResidence = "United States",
                Zipcode = "44870"
            },
            Now);
        var route = new SubmissionRoute
        {
            Kind = SubmissionRouteKind.District,
            DistrictContacts =
            [
                new ContactsForDistrict
                {
                    Country = "usa",
                    District = "6600",
                    EmailAddresses = ["district6600@example.com"]
                }
            ]
        };

        var message = new EmailTemplateService(configuration).BuildMessage(submission, route);

        Assert.Contains("<p>Hi Pat &lt;Parent&gt;,</p>", message.Body);
        Assert.Contains("<p><strong><u>For the submitting family:</u></strong></p>", message.Body);
        Assert.Contains("Talk with your student and complete the <strong>first page of an application</strong>", message.Body);
        Assert.DoesNotContain("Talk to your parents", message.Body);
    }

    [Fact]
    public void EmailTemplate_DerivesDistrict6600ExchangeYearsFromSubmissionYear()
    {
        var configuration = new AppConfiguration { OperatorEmail = "operator@example.com" };
        var submission = SubmissionNormalizer.Normalize(
            new InterestFormSubmissionRequest
            {
                SubmissionType = "Student",
                Name = "Future Student",
                StudentEmail = "student@example.com",
                CountryOfResidence = "United States",
                Zipcode = "44870"
            },
            new DateTimeOffset(2027, 12, 31, 23, 59, 59, TimeSpan.Zero));
        var route = new SubmissionRoute
        {
            Kind = SubmissionRouteKind.District,
            DistrictContacts =
            [
                new ContactsForDistrict
                {
                    Country = "usa",
                    District = "6600",
                    EmailAddresses = ["district6600@example.com"]
                }
            ]
        };

        var message = new EmailTemplateService(configuration).BuildMessage(submission, route);

        Assert.Contains("<strong>August 2028–June/July 2029</strong>", message.Body);
        Assert.DoesNotContain("August 2027–June/July 2028", message.Body);
    }

    [Fact]
    public void EmailTemplate_KeepsGenericFlowForUnsupportedOrAmbiguousDistrict6600Routes()
    {
        var configuration = new AppConfiguration { OperatorEmail = "operator@example.com" };
        var templateService = new EmailTemplateService(configuration);
        var rotarianSubmission = SubmissionNormalizer.Normalize(
            new InterestFormSubmissionRequest
            {
                SubmissionType = "Rotarian",
                Name = "Morgan Chen",
                ContactEmail = "morgan@example.com",
                CountryOfResidence = "United States",
                Zipcode = "44870"
            },
            Now);
        var studentSubmission = SubmissionNormalizer.Normalize(
            new InterestFormSubmissionRequest
            {
                SubmissionType = "Student",
                Name = "Jordan Rivera",
                StudentEmail = "jordan@example.com",
                CountryOfResidence = "United States",
                Zipcode = "44870"
            },
            Now);
        var district6600 = new ContactsForDistrict
        {
            Country = "usa",
            District = "District 6600",
            EmailAddresses = ["district6600@example.com"]
        };

        var rotarianMessage = templateService.BuildMessage(
            rotarianSubmission,
            new SubmissionRoute
            {
                Kind = SubmissionRouteKind.District,
                DistrictContacts = [district6600]
            });
        var ambiguousMessage = templateService.BuildMessage(
            studentSubmission,
            new SubmissionRoute
            {
                Kind = SubmissionRouteKind.District,
                DistrictContacts =
                [
                    district6600,
                    new ContactsForDistrict
                    {
                        Country = "usa",
                        District = "District 6630",
                        EmailAddresses = ["district6630@example.com"]
                    }
                ]
            });

        Assert.Contains("<p>Hello fellow Rotarian,</p>", rotarianMessage.Body);
        Assert.DoesNotContain("The Study Abroad Scholarship Program", rotarianMessage.Body);
        Assert.Contains("Your location matched multiple Rotary districts", ambiguousMessage.Body);
        Assert.DoesNotContain("The Study Abroad Scholarship Program", ambiguousMessage.Body);
    }

    [Fact]
    public async Task Workflow_QuotaFailureLeavesSubmissionRetryPendingAndUnsent()
    {
        var repository = new InMemoryApplicationRepository();
        await repository.UpsertCountryContactsAsync(
            [
                new ContactsForCountry
                {
                    Country = "mexico",
                    EmailAddresses = ["country@example.com"],
                    IsCertified = true
                }
            ],
            CancellationToken.None);

        var sender = new FakeEmailSender
        {
            NextResult = EmailSendResult.Failed(OutboundEmailAttemptStatus.QuotaExceeded, "QuotaExceeded", "max emails per day")
        };
        var workflow = BuildWorkflow(repository, sender);
        var result = await workflow.ProcessAsync(
            new InterestFormSubmissionRequest
            {
                Name = "Jordan Example",
                ContactEmail = "jordan@example.com",
                CountryOfResidence = "Mexico"
            },
            "corr-2",
            CancellationToken.None);

        Assert.Equal(EmailDeliveryStatus.RetryPending, result.Submission.EmailDeliveryStatus);
        Assert.Null(result.Submission.SentOnUtc);
        Assert.NotNull(result.Submission.NextEmailAttemptOnUtc);
    }

    [Fact]
    public async Task Routing_UncertifiedMexicoUsesManualReviewPath()
    {
        var repository = new InMemoryApplicationRepository();
        await repository.UpsertCountryContactsAsync(
            [
                new ContactsForCountry
                {
                    Country = "mexico",
                    IsCertified = false
                }
            ],
            CancellationToken.None);

        var route = await new SubmissionRoutingService(repository, new FakeClock(Now)).RouteAsync(
            SubmissionNormalizer.Normalize(
                new InterestFormSubmissionRequest
                {
                    CountryOfResidence = "Mexico",
                    ContactEmail = "student@example.com"
                },
                Now),
            CancellationToken.None);

        Assert.Equal(SubmissionRouteKind.UncertifiedCountry, route.Kind);
    }

    [Fact]
    public async Task Workflow_CopiesSupportOnlyForRotarianAndOtherSubmissions()
    {
        var repository = new InMemoryApplicationRepository();
        await repository.UpsertDistrictContactsAsync(
            [
                new ContactsForDistrict
                {
                    Country = "usa",
                    District = "6630",
                    EmailAddresses = ["rep@example.com"],
                    ZipCodes = ["44102"]
                }
            ],
            CancellationToken.None);

        var studentSender = new FakeEmailSender();
        var studentWorkflow = BuildWorkflow(repository, studentSender, supportEmail: "support@example.com");
        await studentWorkflow.ProcessAsync(
            new InterestFormSubmissionRequest
            {
                SubmissionType = "Student",
                Name = "Student Example",
                StudentEmail = "student@example.com",
                CountryOfResidence = "United States",
                Zipcode = "44102"
            },
            "corr-support-student",
            CancellationToken.None);

        var studentMessage = Assert.Single(studentSender.SentMessages);
        Assert.DoesNotContain("support@example.com", studentMessage.Recipients);
        Assert.True(studentMessage.IsBodyHtml);
        Assert.Contains("<strong>Student's email:</strong> student@example.com", studentMessage.Body);
        Assert.DoesNotContain("Parent's email", studentMessage.Body);
        Assert.DoesNotContain("Contact email", studentMessage.Body);
        Assert.DoesNotContain("Current age", studentMessage.Body);

        var rotarianSender = new FakeEmailSender();
        var rotarianWorkflow = BuildWorkflow(repository, rotarianSender, supportEmail: "support@example.com");
        await rotarianWorkflow.ProcessAsync(
            new InterestFormSubmissionRequest
            {
                SubmissionType = "Rotarian",
                Name = "Rotarian Example",
                ContactEmail = "rotarian@example.com",
                CountryOfResidence = "United States",
                Zipcode = "44102",
                SubmissionQuestion = "How can our club help a student apply?"
            },
            "corr-support-rotarian",
            CancellationToken.None);

        var rotarianMessage = Assert.Single(rotarianSender.SentMessages);
        Assert.Equal(
            ["rep@example.com", "rotarian@example.com", "support@example.com"],
            rotarianMessage.Recipients);
        Assert.Equal("Rotary Youth Exchange question from Rotarian Example", rotarianMessage.Subject);
        Assert.Contains("<p>Hello fellow Rotarian,</p>", rotarianMessage.Body);
        Assert.Contains("<p><strong><u>For the submitting Rotarian:</u></strong></p>", rotarianMessage.Body);
        Assert.Contains("Thank you for participating in Rotary Youth Exchange", rotarianMessage.Body);
        Assert.Contains("Study Abroad Scholarships offered as part of the program", rotarianMessage.Body);
        Assert.Contains("representatives from District 6630 and our support team have been added", rotarianMessage.Body);
        Assert.Contains("choose <strong>&ldquo;Reply all&rdquo;</strong> when sending additional details or questions", rotarianMessage.Body);
        Assert.Contains("To keep every representative and the support team included", rotarianMessage.Body);
        Assert.Contains("<strong>Question:</strong> How can our club help a student apply?", rotarianMessage.Body);
        Assert.Contains("<p><strong><u>For the Rotary representatives and support team:</u></strong></p>", rotarianMessage.Body);
        Assert.Contains("This question was submitted by a fellow Rotarian.", rotarianMessage.Body);

        var otherSender = new FakeEmailSender();
        var otherWorkflow = BuildWorkflow(repository, otherSender, supportEmail: "support@example.com");
        await otherWorkflow.ProcessAsync(
            new InterestFormSubmissionRequest
            {
                SubmissionType = "Other",
                Name = "Other Example",
                ContactEmail = "other@example.com",
                CountryOfResidence = "United States",
                Zipcode = "44102"
            },
            "corr-support-other",
            CancellationToken.None);

        var otherMessage = Assert.Single(otherSender.SentMessages);
        Assert.Contains("support@example.com", otherMessage.Recipients);
    }

    [Fact]
    public async Task Workflow_IncludesStudentAndParentRecipientsWhenBothEmailsAreProvided()
    {
        var repository = new InMemoryApplicationRepository();
        await repository.UpsertDistrictContactsAsync(
            [
                new ContactsForDistrict
                {
                    Country = "usa",
                    District = "6630",
                    EmailAddresses = ["rep@example.com"],
                    ZipCodes = ["44102"]
                }
            ],
            CancellationToken.None);

        var sender = new FakeEmailSender();
        var workflow = BuildWorkflow(repository, sender);
        await workflow.ProcessAsync(
            new InterestFormSubmissionRequest
            {
                SubmissionType = "Parent",
                Name = "Parent Example",
                StudentEmail = "student@example.com",
                ParentEmail = "parent@example.com",
                ContactEmail = "contact@example.com",
                CountryOfResidence = "United States",
                Zipcode = "44102"
            },
            "corr-student-parent",
            CancellationToken.None);

        var message = Assert.Single(sender.SentMessages);
        Assert.Equal(
            ["rep@example.com", "student@example.com", "parent@example.com", "contact@example.com"],
            message.Recipients);
    }

    [Fact]
    public async Task Delivery_RetryDoesNotResendAlreadySuccessfulMessages()
    {
        var sender = new FakeEmailSender();
        var orchestrator = new EmailDeliveryOrchestrator(sender, new FakeClock(Now));
        var submission = SubmissionNormalizer.Normalize(new InterestFormSubmissionRequest(), Now) with
        {
            EmailDeliveryAttempts =
            [
                new OutboundEmailAttempt
                {
                    MessageKey = "one",
                    MessageType = OutboundEmailMessageType.OperatorFallback,
                    Recipients = ["operator@example.com"],
                    AttemptedOnUtc = Now,
                    Status = OutboundEmailAttemptStatus.Succeeded
                }
            ]
        };

        var delivered = await orchestrator.DeliverAsync(
            submission,
            [
                new OutboundEmailMessage("one", OutboundEmailMessageType.OperatorFallback, ["operator@example.com"], "subject", "body"),
                new OutboundEmailMessage("two", OutboundEmailMessageType.SubmitterConfirmation, ["student@example.com"], "subject", "body")
            ],
            CancellationToken.None);

        var sentMessage = Assert.Single(sender.SentMessages);
        Assert.Equal("two", sentMessage.MessageKey);
        Assert.Equal(EmailDeliveryStatus.Sent, delivered.EmailDeliveryStatus);
    }

    [Fact]
    public async Task Delivery_RecordsPartialAttemptsWhenSenderThrows()
    {
        var sender = new FakeEmailSender
        {
            ThrowOnMessageKey = "two",
            ExceptionToThrow = new FormatException("Invalid email address.")
        };
        var logger = new RecordingLogger<EmailDeliveryOrchestrator>();
        var orchestrator = new EmailDeliveryOrchestrator(sender, new FakeClock(Now), logger);
        var submission = SubmissionNormalizer.Normalize(new InterestFormSubmissionRequest(), Now) with
        {
            CorrelationId = "delivery-correlation"
        };

        var delivered = await orchestrator.DeliverAsync(
            submission,
            [
                new OutboundEmailMessage("one", OutboundEmailMessageType.OperatorFallback, ["operator@example.com"], "subject", "body"),
                new OutboundEmailMessage("two", OutboundEmailMessageType.SubmitterConfirmation, ["bad-address"], "subject", "body")
            ],
            CancellationToken.None);

        Assert.Equal(EmailDeliveryStatus.TerminalFailed, delivered.EmailDeliveryStatus);
        Assert.Null(delivered.SentOnUtc);
        Assert.Equal(Now.AddDays(1), delivered.NextEmailAttemptOnUtc);
        Assert.Equal(2, delivered.EmailDeliveryAttempts.Count);
        Assert.Equal(OutboundEmailAttemptStatus.Succeeded, delivered.EmailDeliveryAttempts[0].Status);
        Assert.Equal(OutboundEmailAttemptStatus.TerminalFailed, delivered.EmailDeliveryAttempts[1].Status);
        Assert.Equal("FormatException", delivered.EmailDeliveryAttempts[1].ProviderCode);
        var warningLog = Assert.Single(
            logger.Entries,
            entry => entry.Level == LogLevel.Warning && entry.Message.Contains("[EmailDeliveryAttemptFailure]"));
        Assert.Contains("FormatException", warningLog.Message);
        var errorLog = Assert.Single(logger.Entries, entry => entry.Level == LogLevel.Error);
        Assert.Contains("[EmailDeliveryFinalFailure]", errorLog.Message);
        Assert.Contains("CosmosSubmissionId", errorLog.Message);
        Assert.Contains("delivery-correlation", errorLog.Message);
        Assert.Contains(submission.Id, errorLog.Message);
        Assert.Contains("FormatException", errorLog.Message);
    }

    [Fact]
    public async Task Delivery_LogsOneFinalFailureAfterMultipleMessageFailures()
    {
        var sender = new FakeEmailSender
        {
            NextResult = EmailSendResult.Failed(
                OutboundEmailAttemptStatus.RetryableFailed,
                "ProviderUnavailable",
                "Provider unavailable.")
        };
        var logger = new RecordingLogger<EmailDeliveryOrchestrator>();
        var orchestrator = new EmailDeliveryOrchestrator(sender, new FakeClock(Now), logger);
        var submission = SubmissionNormalizer.Normalize(new InterestFormSubmissionRequest(), Now);

        await orchestrator.DeliverAsync(
            submission,
            [
                new OutboundEmailMessage("one", OutboundEmailMessageType.OperatorFallback, ["operator@example.com"], "subject", "body"),
                new OutboundEmailMessage("two", OutboundEmailMessageType.SubmitterConfirmation, ["student@example.com"], "subject", "body")
            ],
            CancellationToken.None);

        Assert.Equal(
            2,
            logger.Entries.Count(entry =>
                entry.Level == LogLevel.Warning
                && entry.Message.Contains("[EmailDeliveryAttemptFailure]")));
        var finalFailure = Assert.Single(
            logger.Entries,
            entry => entry.Level == LogLevel.Error
                && entry.Message.Contains("[EmailDeliveryFinalFailure]"));
        Assert.Contains("UnresolvedMessageCount: 2", finalFailure.Message);
        Assert.Contains("OperatorFallback:RetryableFailed:ProviderUnavailable", finalFailure.Message);
        Assert.Contains("SubmitterConfirmation:RetryableFailed:ProviderUnavailable", finalFailure.Message);
    }

    [Fact]
    public async Task Repository_RetriesTerminalFailuresWhenTheyAreDue()
    {
        var repository = new InMemoryApplicationRepository();
        var historicalFailure = SubmissionNormalizer.Normalize(
            new InterestFormSubmissionRequest { Name = "Historical failure" },
            Now.AddDays(-3)) with
        {
            EmailDeliveryStatus = EmailDeliveryStatus.TerminalFailed,
            NextEmailAttemptOnUtc = null
        };
        var scheduledFailure = SubmissionNormalizer.Normalize(
            new InterestFormSubmissionRequest { Name = "Scheduled failure" },
            Now.AddDays(-2)) with
        {
            EmailDeliveryStatus = EmailDeliveryStatus.TerminalFailed,
            NextEmailAttemptOnUtc = Now.AddHours(1)
        };

        await repository.InsertSubmissionAsync(historicalFailure, CancellationToken.None);
        await repository.InsertSubmissionAsync(scheduledFailure, CancellationToken.None);

        var currentlyDue = await repository.GetRetryableUnsentSubmissionsAsync(
            Now,
            Now,
            10,
            CancellationToken.None);
        var dueAfterScheduledTime = await repository.GetRetryableUnsentSubmissionsAsync(
            Now,
            Now.AddHours(1),
            10,
            CancellationToken.None);

        Assert.Equal(historicalFailure.Id, Assert.Single(currentlyDue).Id);
        Assert.Equal(2, dueAfterScheduledTime.Count);
    }

    [Fact]
    public async Task Reporting_IncludesSameMonthFinalMonthAndCountryBreakdown()
    {
        var repository = new InMemoryApplicationRepository();
        await repository.InsertSubmissionAsync(
            WithCosmosTimestamp(SubmissionNormalizer.Normalize(
                new InterestFormSubmissionRequest { CountryOfResidence = "usa" },
                new DateTimeOffset(2026, 2, 5, 0, 0, 0, TimeSpan.Zero))),
            CancellationToken.None);
        await repository.InsertSubmissionAsync(
            WithCosmosTimestamp(SubmissionNormalizer.Normalize(
                new InterestFormSubmissionRequest { CountryOfResidence = "France" },
                new DateTimeOffset(2026, 2, 6, 0, 0, 0, TimeSpan.Zero))),
            CancellationToken.None);

        var buckets = await new ReportingService(repository).GenerateSubmissionsByMonthAsync(
            new DateTimeOffset(2026, 2, 1, 0, 0, 0, TimeSpan.Zero),
            new DateTimeOffset(2026, 2, 28, 0, 0, 0, TimeSpan.Zero),
            CancellationToken.None);

        var bucket = Assert.Single(buckets);
        Assert.Equal("February 2026", bucket.Month);
        Assert.Collection(
            bucket.CountryResults,
            result =>
            {
                Assert.Equal("USA", result.Name);
                Assert.Equal(1, result.NumberOfSubmissions);
            },
            result =>
            {
                Assert.Equal("CANADA", result.Name);
                Assert.Equal(0, result.NumberOfSubmissions);
            },
            result =>
            {
                Assert.Equal("MEXICO", result.Name);
                Assert.Equal(0, result.NumberOfSubmissions);
            },
            result =>
            {
                Assert.Equal("other country", result.Name);
                Assert.Equal(1, result.NumberOfSubmissions);
            });
    }

    [Fact]
    public async Task Reporting_DistrictSubmissionsAreFoundByDistrictCountryAndZipcode()
    {
        var repository = new InMemoryApplicationRepository();
        await repository.UpsertDistrictContactsAsync(
            [
                new ContactsForDistrict
                {
                    Country = "usa",
                    District = "District 1",
                    EmailAddresses = ["usa@example.com"],
                    ZipCodes = ["12345"]
                },
                new ContactsForDistrict
                {
                    Country = "canada",
                    District = "District 2",
                    EmailAddresses = ["canada@example.com"],
                    ZipCodes = ["123"]
                }
            ],
            CancellationToken.None);

        var usaSubmission = SubmissionNormalizer.Normalize(
            new InterestFormSubmissionRequest { CountryOfResidence = "United States", Zipcode = "12345-0000" },
            Now);
        var canadaSubmission = SubmissionNormalizer.Normalize(
            new InterestFormSubmissionRequest { CountryOfResidence = "Canada", Zipcode = "123 ABC" },
            Now);
        await repository.InsertSubmissionAsync(usaSubmission, CancellationToken.None);
        await repository.InsertSubmissionAsync(canadaSubmission, CancellationToken.None);

        var submissions = await new ReportingService(repository).GetSubmissionsByDistrictAsync(
            "District 1",
            Now.AddYears(-1),
            CancellationToken.None);

        var submission = Assert.Single(submissions);
        Assert.Equal(usaSubmission.Id, submission.Id);
    }

    [Theory]
    [InlineData("6600")]
    [InlineData("District 6600")]
    public async Task Reporting_DistrictNumberReturnsCompleteSubmissionsSinceInclusiveDate(string district)
    {
        var repository = new InMemoryApplicationRepository();
        await repository.UpsertDistrictContactsAsync(
            [new ContactsForDistrict
            {
                Country = "usa", District = "District 6600",
                EmailAddresses = ["rep@example.com"], ZipCodes = ["44102"]
            }], CancellationToken.None);
        var student = SubmissionNormalizer.Normalize(new InterestFormSubmissionRequest
        {
            SubmissionType = "Student", Name = "Student Example",
            StudentEmail = "student@example.com", ParentPhone = "555-0101",
            CountryOfResidence = "USA", Zipcode = "44102",
            SubmissionQuestion = "How do I apply?"
        }, Now);
        var parent = student with { Id = "parent", SubmissionType = "Parent", ReceivedOnUtc = Now.AddDays(1) };
        await repository.InsertSubmissionAsync(student, CancellationToken.None);
        await repository.InsertSubmissionAsync(parent, CancellationToken.None);
        await repository.InsertSubmissionAsync(student with { Id = "older", ReceivedOnUtc = Now.AddTicks(-1) }, CancellationToken.None);
        await repository.InsertSubmissionAsync(student with { Id = "elsewhere", Zipcode = "99999" }, CancellationToken.None);

        var results = await new ReportingService(repository).GetSubmissionsByDistrictAsync(
            district, Now.ToOffset(TimeSpan.FromHours(-4)), CancellationToken.None);

        Assert.Equal([parent, student], results);
        Assert.Empty(await new ReportingService(repository).GetSubmissionsByDistrictAsync(
            district, Now.AddDays(2), CancellationToken.None));
    }

    [Fact]
    public async Task Reporting_InterestFormsByDistrictQuarterReturnsMarkdownTable()
    {
        var repository = new InMemoryApplicationRepository();
        await repository.UpsertDistrictContactsAsync(
            [
                new ContactsForDistrict
                {
                    Country = "usa",
                    District = "District 1",
                    EmailAddresses = ["one@example.com"],
                    ZipCodes = ["12345"]
                },
                new ContactsForDistrict
                {
                    Country = "usa",
                    District = "District 2",
                    EmailAddresses = ["two@example.com"],
                    ZipCodes = ["12345"]
                },
                new ContactsForDistrict
                {
                    Country = "canada",
                    District = "District 3",
                    EmailAddresses = ["three@example.com"],
                    ZipCodes = ["A1A"]
                }
            ],
            CancellationToken.None);

        await repository.InsertSubmissionAsync(
            WithCosmosTimestamp(SubmissionNormalizer.Normalize(
                new InterestFormSubmissionRequest { CountryOfResidence = "United States", Zipcode = "12345-0000" },
                new DateTimeOffset(2024, 7, 15, 0, 0, 0, TimeSpan.Zero))),
            CancellationToken.None);
        await repository.InsertSubmissionAsync(
            WithCosmosTimestamp(SubmissionNormalizer.Normalize(
                new InterestFormSubmissionRequest { CountryOfResidence = "United States", Zipcode = "99999" },
                new DateTimeOffset(2026, 7, 2, 0, 0, 0, TimeSpan.Zero))),
            CancellationToken.None);
        await repository.InsertSubmissionAsync(
            WithCosmosTimestamp(SubmissionNormalizer.Normalize(
                new InterestFormSubmissionRequest { CountryOfResidence = "Canada", Zipcode = "A1A 1A1" },
                new DateTimeOffset(2026, 1, 10, 0, 0, 0, TimeSpan.Zero))),
            CancellationToken.None);
        await repository.InsertSubmissionAsync(
            WithCosmosTimestamp(SubmissionNormalizer.Normalize(
                new InterestFormSubmissionRequest { CountryOfResidence = "Mexico" },
                new DateTimeOffset(2026, 2, 5, 0, 0, 0, TimeSpan.Zero))),
            CancellationToken.None);
        await repository.InsertSubmissionAsync(
            WithCosmosTimestamp(SubmissionNormalizer.Normalize(
                new InterestFormSubmissionRequest { CountryOfResidence = "France" },
                new DateTimeOffset(2026, 7, 5, 0, 0, 0, TimeSpan.Zero))),
            CancellationToken.None);
        await repository.InsertSubmissionAsync(
            WithCosmosTimestamp(SubmissionNormalizer.Normalize(
                new InterestFormSubmissionRequest { CountryOfResidence = "United States", Zipcode = "12345" },
                new DateTimeOffset(2024, 6, 30, 0, 0, 0, TimeSpan.Zero))),
            CancellationToken.None);

        var markdown = await new ReportingService(repository).GenerateInterestFormsByDistrictQuarterMarkdownAsync(
            new DateTimeOffset(2026, 7, 13, 0, 0, 0, TimeSpan.Zero),
            CancellationToken.None);

        Assert.StartsWith(
            "| Country | District | 2024 Q3 | 2024 Q4 | 2025 Q1 | 2025 Q2 | 2025 Q3 | 2025 Q4 | 2026 Q1 | 2026 Q2 | 2026 Q3 |",
            markdown);
        Assert.DoesNotContain("2024 Q2", markdown);
        Assert.Contains("| USA | District 1 | 1 | 0 | 0 | 0 | 0 | 0 | 0 | 0 | 0 |", markdown);
        Assert.Contains("| USA | District 2 | 1 | 0 | 0 | 0 | 0 | 0 | 0 | 0 | 0 |", markdown);
        Assert.Contains("| USA | Other | 0 | 0 | 0 | 0 | 0 | 0 | 0 | 0 | 1 |", markdown);
        Assert.Contains("| Canada | District 3 | 0 | 0 | 0 | 0 | 0 | 0 | 1 | 0 | 0 |", markdown);
        Assert.Contains("| Mexico | Other | 0 | 0 | 0 | 0 | 0 | 0 | 1 | 0 | 0 |", markdown);
        Assert.Contains("| Other countries | Other | 0 | 0 | 0 | 0 | 0 | 0 | 0 | 0 | 1 |", markdown);
    }

    [Fact]
    public async Task Reporting_InterestFormsByDistrictQuarterIgnoresTestingDistricts123And321()
    {
        var repository = new InMemoryApplicationRepository();
        await repository.UpsertDistrictContactsAsync(
            [
                new ContactsForDistrict
                {
                    Country = "usa",
                    District = "District 1",
                    EmailAddresses = ["one@example.com"],
                    ZipCodes = ["12345"]
                },
                new ContactsForDistrict
                {
                    Country = "usa",
                    District = "District 321",
                    EmailAddresses = ["test@example.com"],
                    ZipCodes = ["32100"]
                },
                new ContactsForDistrict
                {
                    Country = "usa",
                    District = "District 123",
                    EmailAddresses = ["test123@example.com"],
                    ZipCodes = ["12300"]
                }
            ],
            CancellationToken.None);

        await repository.InsertSubmissionAsync(
            WithCosmosTimestamp(SubmissionNormalizer.Normalize(
                new InterestFormSubmissionRequest { CountryOfResidence = "United States", Zipcode = "12345" },
                new DateTimeOffset(2026, 7, 2, 0, 0, 0, TimeSpan.Zero))),
            CancellationToken.None);
        await repository.InsertSubmissionAsync(
            WithCosmosTimestamp(SubmissionNormalizer.Normalize(
                new InterestFormSubmissionRequest { CountryOfResidence = "United States", Zipcode = "32100" },
                new DateTimeOffset(2026, 7, 3, 0, 0, 0, TimeSpan.Zero))),
            CancellationToken.None);
        await repository.InsertSubmissionAsync(
            WithCosmosTimestamp(SubmissionNormalizer.Normalize(
                new InterestFormSubmissionRequest { CountryOfResidence = "United States", Zipcode = "12300" },
                new DateTimeOffset(2026, 7, 3, 0, 0, 0, TimeSpan.Zero))),
            CancellationToken.None);
        await repository.InsertSubmissionAsync(
            WithCosmosTimestamp(SubmissionNormalizer.Normalize(
                new InterestFormSubmissionRequest { CountryOfResidence = "United States", Zipcode = "321" },
                new DateTimeOffset(2026, 7, 3, 0, 0, 0, TimeSpan.Zero))),
            CancellationToken.None);
        var routedTestingDistrictSubmission = WithCosmosTimestamp(SubmissionNormalizer.Normalize(
            new InterestFormSubmissionRequest { CountryOfResidence = "United States", Zipcode = "99999" },
            new DateTimeOffset(2026, 7, 4, 0, 0, 0, TimeSpan.Zero))) with
        {
            RoutedDistricts = ["321"]
        };
        await repository.InsertSubmissionAsync(routedTestingDistrictSubmission, CancellationToken.None);

        var markdown = await new ReportingService(repository).GenerateInterestFormsByDistrictQuarterMarkdownAsync(
            new DateTimeOffset(2026, 7, 13, 0, 0, 0, TimeSpan.Zero),
            CancellationToken.None);

        Assert.Contains("| USA | District 1 | 0 | 0 | 0 | 0 | 0 | 0 | 0 | 0 | 1 |", markdown);
        Assert.DoesNotContain("| USA | District 321 |", markdown);
        Assert.DoesNotContain("| USA | 321 |", markdown);
        Assert.DoesNotContain("| USA | District 123 |", markdown);
        Assert.DoesNotContain("| USA | 123 |", markdown);
        Assert.DoesNotContain("| USA | Other |", markdown);
    }

    [Fact]
    public async Task Reporting_InterestFormsByDistrictQuarterCountsOldAndNewSubmissionShapes()
    {
        var repository = new InMemoryApplicationRepository();
        await repository.UpsertDistrictContactsAsync(
            [
                new ContactsForDistrict
                {
                    Country = "usa",
                    District = "District 6630",
                    EmailAddresses = ["usa@example.com"],
                    ZipCodes = ["44102"]
                },
                new ContactsForDistrict
                {
                    Country = "canada",
                    District = "District 5550",
                    EmailAddresses = ["canada@example.com"],
                    ZipCodes = ["A1A"]
                }
            ],
            CancellationToken.None);

        var legacyJsonTimestamp = new DateTimeOffset(2024, 8, 3, 0, 0, 0, TimeSpan.Zero).ToUnixTimeSeconds();
        var oldJsonSubmission = JsonConvert.DeserializeObject<NormalizedInterestFormSubmission>(
            $$"""
            {
              "id": "legacy-json",
              "Type": "InterestFormSubmission",
              "_ts": {{legacyJsonTimestamp}},
              "IsInterestedInHosting": "no",
              "SubmissionQuestion": "Can I study in Japan?",
              "Gender": "female",
              "Email": "legacy@example.com",
              "Phone": "555-111-2222",
              "CountryOfResidence": "The United States",
              "Zipcode": "44102-1234",
              "CountryChoiceOne": "Japan",
              "ReceivedOnUtc": "2026-07-01T00:00:00Z"
            }
            """)!;
        var oldCosmosTimestampSubmission = new NormalizedInterestFormSubmission
        {
            Id = "legacy-ts",
            CountryOfResidence = "Canada",
            Zipcode = "A1A 1A1",
            ReceivedOnUtc = default,
            CosmosTimestamp = new DateTimeOffset(2025, 10, 10, 0, 0, 0, TimeSpan.Zero).ToUnixTimeSeconds()
        };
        var newSubmission = SubmissionNormalizer.Normalize(
            new InterestFormSubmissionRequest
            {
                CountryOfResidence = "Mexico",
                SubmissionType = "Student",
                StudentEmail = "student@example.com"
            },
            new DateTimeOffset(2024, 7, 2, 0, 0, 0, TimeSpan.Zero)) with
        {
            CosmosTimestamp = new DateTimeOffset(2020, 1, 2, 0, 0, 0, TimeSpan.Zero).ToUnixTimeSeconds()
        };

        await repository.InsertSubmissionAsync(oldJsonSubmission, CancellationToken.None);
        await repository.InsertSubmissionAsync(oldCosmosTimestampSubmission, CancellationToken.None);
        await repository.InsertSubmissionAsync(newSubmission, CancellationToken.None);

        var markdown = await new ReportingService(repository).GenerateInterestFormsByDistrictQuarterMarkdownAsync(
            new DateTimeOffset(2026, 7, 13, 0, 0, 0, TimeSpan.Zero),
            CancellationToken.None);

        Assert.Contains("| USA | District 6630 | 0 | 0 | 0 | 0 | 0 | 0 | 0 | 0 | 1 |", markdown);
        Assert.Contains("| Canada | District 5550 | 0 | 0 | 0 | 0 | 0 | 1 | 0 | 0 | 0 |", markdown);
        Assert.Contains("| Mexico | Other | 1 | 0 | 0 | 0 | 0 | 0 | 0 | 0 | 0 |", markdown);
    }

    [Fact]
    public async Task Reporting_SentInterestFormsByDistrictMonthStartsInAugust2026AndUsesSentOnUtcRange()
    {
        var repository = new InMemoryApplicationRepository();
        var sentAtRangeStart = SubmissionNormalizer.Normalize(
            new InterestFormSubmissionRequest { CountryOfResidence = "Mexico" },
            new DateTimeOffset(2026, 8, 2, 0, 0, 0, TimeSpan.Zero)) with
        {
            SentOnUtc = new DateTimeOffset(2026, 8, 1, 0, 0, 0, TimeSpan.Zero),
            CosmosTimestamp = new DateTimeOffset(2026, 8, 2, 0, 0, 0, TimeSpan.Zero).ToUnixTimeSeconds()
        };
        var unsentSubmission = SubmissionNormalizer.Normalize(
            new InterestFormSubmissionRequest { CountryOfResidence = "Canada" },
            new DateTimeOffset(2026, 9, 3, 0, 0, 0, TimeSpan.Zero)) with
        {
            SentOnUtc = null,
            CosmosTimestamp = new DateTimeOffset(2026, 9, 3, 0, 0, 0, TimeSpan.Zero).ToUnixTimeSeconds()
        };
        var sentAtRangeEnd = SubmissionNormalizer.Normalize(
            new InterestFormSubmissionRequest { CountryOfResidence = "USA" },
            new DateTimeOffset(2026, 9, 4, 0, 0, 0, TimeSpan.Zero)) with
        {
            SentOnUtc = new DateTimeOffset(2026, 10, 1, 0, 0, 0, TimeSpan.Zero)
        };
        var receivedInsideButSentOutside = SubmissionNormalizer.Normalize(
            new InterestFormSubmissionRequest { CountryOfResidence = "France" },
            new DateTimeOffset(2026, 9, 5, 0, 0, 0, TimeSpan.Zero)) with
        {
            SentOnUtc = new DateTimeOffset(2026, 7, 31, 23, 59, 59, TimeSpan.Zero)
        };
        var ignoredTestingZip321 = SubmissionNormalizer.Normalize(
            new InterestFormSubmissionRequest { CountryOfResidence = "USA", Zipcode = " 321 " },
            new DateTimeOffset(2026, 8, 6, 0, 0, 0, TimeSpan.Zero)) with
        {
            SentOnUtc = new DateTimeOffset(2026, 8, 6, 1, 0, 0, TimeSpan.Zero),
            RoutedDistricts = ["District 1"]
        };

        await repository.InsertSubmissionAsync(sentAtRangeStart, CancellationToken.None);
        await repository.InsertSubmissionAsync(unsentSubmission, CancellationToken.None);
        await repository.InsertSubmissionAsync(sentAtRangeEnd, CancellationToken.None);
        await repository.InsertSubmissionAsync(receivedInsideButSentOutside, CancellationToken.None);
        await repository.InsertSubmissionAsync(ignoredTestingZip321, CancellationToken.None);

        var markdown = await new ReportingService(repository).GenerateSentInterestFormsByDistrictMonthMarkdownAsync(
            new DateTimeOffset(2026, 9, 13, 0, 0, 0, TimeSpan.Zero),
            CancellationToken.None);

        Assert.Contains("| Country | District | 2026-08 | 2026-09 |", markdown);
        Assert.Contains("| Mexico | Other | 1 | 0 |", markdown);
        Assert.DoesNotContain("| Canada |", markdown);
        Assert.DoesNotContain("| USA |", markdown);
        Assert.DoesNotContain("| Other countries |", markdown);
    }

    [Fact]
    public void Configuration_DoesNotDefaultMaintenanceEmails()
    {
        var configuration = new ConfigurationBuilder().Build();

        var appConfiguration = AppConfiguration.FromConfiguration(configuration);

        Assert.Equal(string.Empty, appConfiguration.SendingEmailAddress);
        Assert.Equal(string.Empty, appConfiguration.OperatorEmail);
        Assert.Equal(string.Empty, appConfiguration.SupportEmail);
    }

    [Fact]
    public void Configuration_ReadsSenderMaintenanceAndSafeRecipientFromSettings()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["sendingEmailAddress"] = "sender@example.test",
                ["operatorEmail"] = "operator@example.test",
                ["supportEmail"] = "support@example.test",
                ["nonProductionSafeRecipient"] = "safe@example.test"
            })
            .Build();

        var appConfiguration = AppConfiguration.FromConfiguration(configuration);

        Assert.Equal("sender@example.test", appConfiguration.SendingEmailAddress);
        Assert.Equal("operator@example.test", appConfiguration.OperatorEmail);
        Assert.Equal("support@example.test", appConfiguration.SupportEmail);
        Assert.Equal("safe@example.test", appConfiguration.NonProductionSafeRecipient);
    }

    [Fact]
    public async Task SmtpSender_BlocksNonProductionEmailWithoutSafeRecipient()
    {
        var sender = new SmtpEmailSender(new AppConfiguration
        {
            AppEnvironment = "test",
            SendingEmailAddress = "sender@example.test",
            SendingEmailPassword = "unused-because-send-is-blocked"
        });

        var result = await sender.SendAsync(
            new OutboundEmailMessage("message", OutboundEmailMessageType.OperatorFallback, ["real@example.com"], "subject", "body"),
            CancellationToken.None);

        Assert.Equal(OutboundEmailAttemptStatus.TerminalFailed, result.Status);
        Assert.Equal("UnsafeNonProductionEmailBlocked", result.ProviderCode);
    }

    [Fact]
    public async Task SmtpSender_LogsNumberedPreflightFailureWithoutSecretValues()
    {
        const string senderAddress = "sender@example.com";
        const string smtpPassword = "super-secret-password";
        var logger = new RecordingLogger<SmtpEmailSender>();
        var sender = new SmtpEmailSender(
            new AppConfiguration
            {
                AppEnvironment = "prod",
                SendingEmailAddress = senderAddress,
                SendingEmailPassword = smtpPassword
            },
            logger);

        var result = await sender.SendAsync(
            new OutboundEmailMessage(
                "message",
                OutboundEmailMessageType.OperatorFallback,
                [],
                "subject",
                "body"),
            CancellationToken.None);

        Assert.Equal(OutboundEmailAttemptStatus.TerminalFailed, result.Status);
        Assert.Equal("NoRecipients", result.ProviderCode);
        var logText = string.Join(Environment.NewLine, logger.Entries.Select(entry => entry.Message));
        Assert.Contains("[EmailTrace 11 FAILED]", logText);
        Assert.Contains("NoRecipients", logText);
        Assert.DoesNotContain(senderAddress, logText);
        Assert.DoesNotContain(smtpPassword, logText);
    }

    [Fact]
    public void SmtpSender_PutsAllRecipientsOnOneVisibleToHeader()
    {
        var mimeMessage = SmtpEmailSender.BuildMimeMessage(
            new OutboundEmailMessage(
                "message",
                OutboundEmailMessageType.DistrictRepresentative,
                ["representative@example.com", "student@example.com", "parent@example.com"],
                "subject",
                "body"),
            "sender@example.com",
            ["representative@example.com", "student@example.com", "parent@example.com"]);

        Assert.Equal(
            ["representative@example.com", "student@example.com", "parent@example.com"],
            mimeMessage.To.Mailboxes.Select(mailbox => mailbox.Address));
        Assert.Single(mimeMessage.Headers, header => header.Id == HeaderId.To);
    }

    [Fact]
    public void SmtpSender_ClassifiesQuotaFailuresAsQuotaExceeded()
    {
        var result = SmtpEmailSender.Classify(new InvalidOperationException("Provider rejected send: max emails per day exceeded."));

        Assert.Equal(OutboundEmailAttemptStatus.QuotaExceeded, result.Status);
        Assert.Equal("QuotaExceeded", result.ProviderCode);
    }

    [Fact]
    public async Task Workflow_PersistsPendingSubmissionBeforeEmailIsSent()
    {
        var repository = new InMemoryApplicationRepository();
        var observedPersistedState = false;
        var sender = new FakeEmailSender
        {
            BeforeSendAsync = async () =>
            {
                var retryable = await repository.GetRetryableUnsentSubmissionsAsync(
                    Now.AddDays(1),
                    Now,
                    10,
                    CancellationToken.None);
                var persisted = Assert.Single(retryable);
                Assert.Equal(EmailDeliveryStatus.Pending, persisted.EmailDeliveryStatus);
                Assert.Null(persisted.SentOnUtc);
                Assert.Equal("Cleveland High School", persisted.School);
                Assert.Equal("Lakewood High School", persisted.ParentEnteredSchool);
                Assert.Contains("No district contact found for zipcode", persisted.Errors);
                observedPersistedState = true;
            }
        };

        var result = await BuildWorkflow(repository, sender).ProcessAsync(
            new InterestFormSubmissionRequest
            {
                SubmissionType = "Parent",
                ContactEmail = "parent@example.com",
                CountryOfResidence = "United States",
                Zipcode = "44102",
                School = "Cleveland High School",
                ParentEnteredSchool = "Lakewood High School"
            },
            "corr-persist-before-send",
            CancellationToken.None);

        Assert.True(observedPersistedState);
        Assert.Equal(EmailDeliveryStatus.Sent, result.Submission.EmailDeliveryStatus);
        Assert.NotNull(result.Submission.SentOnUtc);
    }

    [Fact]
    public void SmtpSender_TreatsProviderTimeoutAsHandledRetryableFailure()
    {
        var exception = new TaskCanceledException("SMTP provider did not respond before the timeout.");

        var result = SmtpEmailSender.Classify(exception);

        Assert.True(SmtpEmailSender.IsHandledSmtpException(exception));
        Assert.Equal(OutboundEmailAttemptStatus.RetryableFailed, result.Status);
        Assert.Equal(nameof(TaskCanceledException), result.ProviderCode);
    }

    [Fact]
    public void SmtpSender_UsesBoundedExponentialRetryDelay()
    {
        var firstDelay = SmtpEmailSender.GetRetryDelay(1);
        var secondDelay = SmtpEmailSender.GetRetryDelay(2);

        Assert.InRange(firstDelay, TimeSpan.FromMilliseconds(500), TimeSpan.FromMilliseconds(1_000));
        Assert.InRange(secondDelay, TimeSpan.FromMilliseconds(1_000), TimeSpan.FromMilliseconds(1_500));
    }

    [Fact]
    public void RetryTimeZone_ResolvesEasternAcrossSupportedRuntimeIds()
    {
        var timeZone = RetryTimeZone.Resolve("Eastern Standard Time");

        Assert.NotEqual(TimeZoneInfo.Utc.Id, timeZone.Id);
    }

    [Fact]
    public async Task EmailRetryService_LimitsEachRunByRecipientQuotaUnits()
    {
        var repository = new InMemoryApplicationRepository();
        var submissionsToInsert = (EmailRetryService.MaxRecipientUnitsPerRun / 2) + 1;
        for (var index = 0; index < submissionsToInsert; index++)
        {
            await repository.InsertSubmissionAsync(
                SubmissionNormalizer.Normalize(
                    new InterestFormSubmissionRequest
                    {
                        Name = $"Retry {index}",
                        ContactEmail = $"retry-{index}@example.com"
                    },
                    Now.AddDays(-2)),
                CancellationToken.None);
        }

        var sender = new FakeEmailSender();
        var clock = new FakeClock(Now);
        var configuration = new AppConfiguration
        {
            AppEnvironment = "test",
            OperatorEmail = "operator@example.com",
            NonProductionSafeRecipient = "sink@example.com"
        };
        var service = new EmailRetryService(
            repository,
            new SubmissionRoutingService(repository, clock),
            new EmailTemplateService(configuration),
            new EmailDeliveryOrchestrator(sender, clock),
            clock,
            configuration);

        var result = await service.RetryAsync(CancellationToken.None);
        var remaining = await repository.GetRetryableUnsentSubmissionsAsync(
            Now.AddDays(1),
            Now,
            10,
            CancellationToken.None);

        Assert.Equal(125, result.Attempted);
        Assert.Equal(125, result.Sent);
        Assert.Equal(125, sender.SentMessages.Count);
        Assert.All(sender.SentMessages, message => Assert.Equal(2, message.Recipients.Count));
        Assert.Equal(EmailRetryService.MaxRecipientUnitsPerRun, result.RecipientUnitsAttempted);
        Assert.True(result.StoppedForRecipientBudget);
        Assert.False(result.StoppedForQuota);
        Assert.Single(remaining);
    }

    private static SubmissionWorkflow BuildWorkflow(
        InMemoryApplicationRepository repository,
        FakeEmailSender sender,
        string supportEmail = "")
    {
        var clock = new FakeClock(Now);
        var appConfiguration = new AppConfiguration
        {
            AppEnvironment = "test",
            SendingEmailAddress = "operator@example.com",
            OperatorEmail = "operator@example.com",
            SupportEmail = supportEmail,
            NonProductionSafeRecipient = "sink@example.com"
        };

        return new SubmissionWorkflow(
            repository,
            new SubmissionRoutingService(repository, clock),
            new EmailTemplateService(appConfiguration),
            new EmailDeliveryOrchestrator(sender, clock),
            clock);
    }

    private static NormalizedInterestFormSubmission WithCosmosTimestamp(NormalizedInterestFormSubmission submission)
    {
        return submission with
        {
            CosmosTimestamp = submission.ReceivedOnUtc.ToUnixTimeSeconds()
        };
    }

    private sealed class FakeClock(DateTimeOffset now) : IClock
    {
        public DateTimeOffset UtcNow => now;
    }

    private sealed class RecordingLogger<T> : ILogger<T>
    {
        public List<(LogLevel Level, string Message)> Entries { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull
        {
            return null;
        }

        public bool IsEnabled(LogLevel logLevel)
        {
            return true;
        }

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            Entries.Add((logLevel, formatter(state, exception)));
        }
    }

    private sealed class FakeEmailSender : IEmailSender
    {
        public List<OutboundEmailMessage> SentMessages { get; } = [];

        public EmailSendResult NextResult { get; init; } = EmailSendResult.Success();

        public string? ThrowOnMessageKey { get; init; }

        public Exception ExceptionToThrow { get; init; } = new InvalidOperationException("Send failed.");

        public Func<Task>? BeforeSendAsync { get; init; }

        public async Task<EmailSendResult> SendAsync(OutboundEmailMessage message, CancellationToken cancellationToken)
        {
            if (BeforeSendAsync is not null)
            {
                await BeforeSendAsync();
            }

            SentMessages.Add(message);
            if (string.Equals(message.MessageKey, ThrowOnMessageKey, StringComparison.Ordinal))
            {
                throw ExceptionToThrow;
            }

            return NextResult;
        }
    }
}
