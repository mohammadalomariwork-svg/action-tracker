using System.Collections.Concurrent;
using System.Text.Json.Nodes;
using ActionTracker.Application.Helpers;
using ActionTracker.Application.Common.Interfaces;
using ActionTracker.Application.Features.DocumentAi;
using ActionTracker.Application.Features.DocumentAi.DTOs;
using ActionTracker.Application.Features.DocumentAi.Interfaces;
using ActionTracker.Application.Features.Notifications;
using ActionTracker.Application.Features.Notifications.DTOs;

namespace ActionTracker.Tests.Unit.ProjectMeetings;

/// <summary>
/// WO-2026-14 MM-2 test stand-ins: a scripted document service (no real call — 6.4), the feature's
/// settings, and an in-app notification recorder. Shared by the job's unit tests and the routes'
/// integration tests.
/// </summary>
public static class MeetingTestKit
{
    /// <summary>A minutes answer (<c>data</c>) with <paramref name="actions"/> action items.</summary>
    public static string MinutesJson(int actions = 2, string? title = "Board meeting 3", string meetingDate = "2026-11-20", int typeId = 2)
    {
        var items = new JsonArray(Enumerable.Range(1, actions).Select(i => (JsonNode)new JsonObject
        {
            ["action_number"] = $"A{i}",
            ["action_description"] = $"Action number {i} <b>from</b> the minutes",
            ["owner"] = "Finance",
            ["planned_closure_date"] = "2026-12-15",
            ["status"] = 1,
            ["priority"] = i == 1 ? "High" : "",
            ["related_discussion_item"] = "1",
            ["notes"] = "",
        }).ToArray());
        return new JsonObject
        {
            ["document_title"] = title,
            ["document_type_id"] = typeId,
            ["document_date"] = "2026-11-21",
            ["is_confidential"] = false,
            ["document_summary"] = "Summary.",
            ["committee_meetings"] = new JsonObject
            {
                ["meeting_number"] = "3-2026",
                ["meeting_date"] = meetingDate,
                ["committee_meeting_attendees"] = new JsonArray(new JsonObject { ["name"] = "Chair", ["is_present"] = true }),
                ["committee_meeting_discussion_items"] = new JsonArray(new JsonObject { ["item_number"] = "1", ["title"] = "Budget", ["decision"] = 2 }),
                ["committee_meeting_action_items"] = items,
            },
        }.ToJsonString();
    }

    public static ExtractionResult Result(string? dataJson) => new()
    {
        FileName = "minutes.pdf", PageCount = 3, OutputFormat = "json", DataJson = dataJson, Model = "test-model",
        InputTokens = 1000, OutputTokens = 200, Cost = 0.01m, DurationMs = 1234, Warning = "",
    };

    public static ConverterResult<T> Fail<T>(ConverterFailureKind kind, ConverterOperation op, int? status = null) =>
        ConverterResult<T>.Fail(new ConverterFailure { Kind = kind, Operation = op, StatusCode = status });

    public static ConverterJob JobState(string status, int? done = null, int? total = null, string error = "") =>
        new("job-1", "ExtractData", status, done, total, error, "");
}

/// <summary>A scripted ConverterAPI: answers come from the queues; every call is counted; nothing leaves the process.</summary>
public sealed class FakeExtractionClient : IDocumentExtractionClient
{
    public ConcurrentQueue<Func<ConverterResult<string>>> StartAnswers { get; } = new();
    public ConcurrentQueue<Func<ConverterResult<ConverterJob>>> JobAnswers { get; } = new();
    public ConcurrentQueue<Func<ConverterResult<ExtractionResult>>> ResultAnswers { get; } = new();
    public ConcurrentQueue<Func<ConverterResult<ExtractionResult>>> ExtractAnswers { get; } = new();

    public int StartCalls, JobCalls, ResultCalls, ExtractCalls;

    /// <summary>Every request that carried the file (Start and the direct Extract).</summary>
    public ConcurrentQueue<(string FileName, int Bytes, string Reference, ExtractionPrompts Prompts)> FilesSent { get; } = new();

    public Task<ConverterResult<string>> GetServerTimeAsync(DocumentAiConnection c, string r, CancellationToken ct = default) =>
        throw new InvalidOperationException("Not used by the import.");

    public Task<ConverterResult<ConverterCapabilities>> GetCapabilitiesAsync(DocumentAiConnection c, string r, CancellationToken ct = default) =>
        throw new InvalidOperationException("Not used by the import.");

    public Task<ConverterResult<string>> StartExtractAsync(DocumentAiConnection c, ExtractionRequest request, CancellationToken ct = default)
    {
        Interlocked.Increment(ref StartCalls);
        Record(request);
        return Task.FromResult(Next(StartAnswers, "StartExtract"));
    }

    public Task<ConverterResult<ConverterJob>> GetJobAsync(DocumentAiConnection c, string jobId, string r, CancellationToken ct = default)
    {
        Interlocked.Increment(ref JobCalls);
        return Task.FromResult(Next(JobAnswers, "GetJob"));
    }

    public Task<ConverterResult<ExtractionResult>> GetJobResultAsync(DocumentAiConnection c, string jobId, string r, CancellationToken ct = default)
    {
        Interlocked.Increment(ref ResultCalls);
        return Task.FromResult(Next(ResultAnswers, "GetJobResult"));
    }

    public Task<ConverterResult<ExtractionResult>> ExtractAsync(DocumentAiConnection c, ExtractionRequest request, CancellationToken ct = default)
    {
        Interlocked.Increment(ref ExtractCalls);
        Record(request);
        return Task.FromResult(Next(ExtractAnswers, "Extract"));
    }

    private void Record(ExtractionRequest request)
    {
        using var copy = new MemoryStream();
        request.Content.CopyTo(copy);
        FilesSent.Enqueue((request.FileName, (int)copy.Length, request.Reference, request.Prompts));
    }

    private static T Next<T>(ConcurrentQueue<Func<T>> answers, string call) =>
        answers.TryDequeue(out var next) ? next() : throw new InvalidOperationException($"No scripted answer for {call}.");
}

/// <summary>The feature's settings as a switch: on (with a fake connection — never a real key) or off.</summary>
public sealed class FakeDocumentAi : IDocumentAiConfigService
{
    public bool Enabled { get; set; } = true;
    public int MaxWaitMinutes { get; set; } = 30;
    public int ImportsPerHour { get; set; } = 10;

    public Task<DocumentAiSettings> EnsureAvailableAsync(CancellationToken ct = default) =>
        Enabled
            ? Task.FromResult(new DocumentAiSettings(new DocumentAiConnection("https://converter.test.invalid/OConverter", "fake-key-for-tests"), MaxWaitMinutes, ImportsPerHour))
            : throw new DocumentAiUnavailableException();

    public Task<bool> IsActiveAsync(CancellationToken ct = default) => Task.FromResult(Enabled);
    public Task<DocumentAiConfigDto> GetAsync(CancellationToken ct = default) => throw new NotSupportedException();
    public Task<DocumentAiConfigDto> UpdateAsync(UpdateDocumentAiConfigDto dto, string? userId, CancellationToken ct = default) => throw new NotSupportedException();
    public Task<DocumentAiTestResultDto> TestAsync(string? userId, CancellationToken ct = default) => throw new NotSupportedException();
}

/// <summary>Records the in-app notifications the import sends.</summary>
public sealed class RecordingNotifications : INotificationService
{
    public ConcurrentQueue<CreateNotificationDto> Sent { get; } = new();

    public Task<NotificationDto> CreateAsync(CreateNotificationDto dto)
    {
        Sent.Enqueue(dto);
        return Task.FromResult(new NotificationDto());
    }

    public Task CreateBulkAsync(List<CreateNotificationDto> dtos) { foreach (var d in dtos) Sent.Enqueue(d); return Task.CompletedTask; }
    public Task<PagedResult<NotificationDto>> GetByUserAsync(string userId, int page, int pageSize, bool? isRead, string? type) => throw new NotSupportedException();
    public Task<NotificationSummaryDto> GetSummaryAsync(string userId) => throw new NotSupportedException();
    public Task MarkAsReadAsync(Guid notificationId, string userId) => throw new NotSupportedException();
    public Task MarkAllAsReadAsync(string userId) => throw new NotSupportedException();
    public Task<int> GetUnreadCountAsync(string userId) => throw new NotSupportedException();
    public Task DeleteAsync(Guid notificationId, string userId) => throw new NotSupportedException();
    public Task DeleteAllReadAsync(string userId) => throw new NotSupportedException();
}

public sealed class FixedBackground : IBackgroundContext
{
    public FixedBackground(bool isBackground) => IsBackground = isBackground;
    public bool IsBackground { get; }
}
