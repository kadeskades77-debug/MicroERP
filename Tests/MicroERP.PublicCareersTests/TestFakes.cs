using MicroERP.Application.Common.Email.DTOs;
using MicroERP.Application.Common.Email.Interfaces;
using MicroERP.Application.Common.Files;
using MicroERP.Application.Common.Files.Interfaces;
using MicroERP.Application.Common.Models;
using MicroERP.Application.Features.Audit.DTOs;
using MicroERP.Application.Features.Audit.Interfaces;
using MicroERP.Application.Features.Notifications.DTOs;
using MicroERP.Application.Features.Notifications.Interfaces;
using MicroERP.Application.Features.Recruitment.PublicCareers.Interfaces;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace MicroERP.PublicCareersTests;

public sealed class FakeFormFile : IFormFile
{
    private readonly byte[] _content;

    public FakeFormFile(byte[] content, string fileName, string contentType)
    {
        _content = content;
        FileName = fileName;
        ContentType = contentType;
    }

    public string ContentType { get; }

    public string FileName { get; }

    public string Name => FileName;

    public long Length => _content.Length;

    public string ContentDisposition { get; set; } = string.Empty;

    public IHeaderDictionary Headers { get; } = new HeaderDictionary();

    public void CopyTo(Stream target) => target.Write(_content, 0, _content.Length);

    public Task CopyToAsync(Stream target, CancellationToken cancellationToken = default)
    {
        target.Write(_content, 0, _content.Length);
        return Task.CompletedTask;
    }

    public Stream OpenReadStream() => new MemoryStream(_content);

    public static FakeFormFile CreatePdf()
    {
        var bytes = System.Text.Encoding.ASCII.GetBytes("%PDF-1.4 fake test content");
        return new FakeFormFile(bytes, "cv.pdf", "application/pdf");
    }
}

public sealed class FakeFileStorageService : IFileStorageService
{
    public List<(IFormFile File, string Folder)> SavedFiles { get; } = new();

    public List<string> DeletedFiles { get; } = new();

    public Task<Result<string>> SaveFileAsync(
        IFormFile file,
        string folder,
        CancellationToken cancellationToken = default)
    {
        SavedFiles.Add((file, folder));
        var relativePath = $"{folder}/aabbccddeeff00112233445566778899.pdf";
        return Task.FromResult(Result<string>.Succeeded(relativePath, "File saved successfully."));
    }

    public Task<Result> DeleteFileAsync(
        string filePath,
        CancellationToken cancellationToken = default)
    {
        DeletedFiles.Add(filePath);
        return Task.FromResult(Result.Succeeded("File does not exist."));
    }

    public Task<Result<FileStreamResult>> GetFileAsync(
        string filePath,
        CancellationToken cancellationToken = default)
    {
        throw new NotImplementedException();
    }
}

public sealed class FakeAuditService : IAuditService
{
    public List<(string Action, string EntityName, string? EntityId)> LoggedEntries { get; } = new();

    public Task LogAsync(
        string action,
        string entityName,
        string? entityId = null,
        object? oldValues = null,
        object? newValues = null,
        CancellationToken cancellationToken = default)
    {
        LoggedEntries.Add((action, entityName, entityId));
        return Task.CompletedTask;
    }

    public Task<Result<PagedResult<AuditLogDto>>> GetAllAsync(
        AuditLogFilterDto dto) => throw new NotImplementedException();

    public Task<Result<AuditLogDetailsDto>> GetByIdAsync(int id) =>
        throw new NotImplementedException();

    public Task<Result<PagedResult<AuditLogDto>>> GetByEmployeeIdAsync(
        int employeeId, int pageNumber = 1, int pageSize = 20) =>
        throw new NotImplementedException();

    public Task<Result<PagedResult<AuditLogDto>>> GetByUserIdAsync(
        string userId, int pageNumber = 1, int pageSize = 20,
        CancellationToken cancellationToken = default) =>
        throw new NotImplementedException();
}

public sealed class FakeNotificationService : INotificationService
{
    public List<CreateNotificationDto> Created { get; } = new();

    public Exception? ExceptionToThrow { get; set; }

    public string? FailureMessage { get; set; }

    /// <summary>
    /// Invoked after a notification is recorded, before CreateAsync returns.
    /// Used by tests to observe state at delivery time (for example,
    /// that an application was persisted before notification delivery).
    /// </summary>
    public Action<CreateNotificationDto>? OnCreate { get; set; }

    public Task<Result<NotificationDto>> CreateAsync(
        CreateNotificationDto dto,
        CancellationToken ct = default)
    {
        if (ExceptionToThrow is not null)
        {
            throw ExceptionToThrow;
        }

        if (FailureMessage is not null)
        {
            return Task.FromResult(
                Result<NotificationDto>.Failure(FailureMessage));
        }

        Created.Add(dto);

        OnCreate?.Invoke(dto);

        return Task.FromResult(
            Result<NotificationDto>.Succeeded(new NotificationDto(), "ok"));
    }

    public Task<Result> MarkAsReadAsync(int notificationId, CancellationToken ct = default) =>
        Task.FromResult(Result.Succeeded());

    public Task<Result> MarkAllAsReadAsync(CancellationToken ct = default) =>
        Task.FromResult(Result.Succeeded());
}

public sealed class FakeLogger<T> : ILogger<T>
{
    public sealed record Entry(
        LogLevel Level,
        string Message,
        Exception? Exception);

    public List<Entry> Entries { get; } = new();

    public IDisposable? BeginScope<TState>(
        TState state) where TState : notnull => null;

    public bool IsEnabled(LogLevel logLevel) => true;

    public void Log<TState>(
        LogLevel logLevel,
        EventId eventId,
        TState state,
        Exception? exception,
        Func<TState, Exception?, string> formatter)
    {
        Entries.Add(
            new Entry(logLevel, formatter(state, exception), exception));
    }
}

public sealed class FakeEmailService : IEmailService
{
    public List<EmailMessage> SentMessages { get; } = new();

    public Exception? ExceptionToThrow { get; set; }

    /// <summary>
    /// Invoked after a message is recorded, before SendAsync returns.
    /// Used by tests to observe state at delivery time (for example,
    /// that a challenge was persisted before email delivery).
    /// </summary>
    public Action<EmailMessage>? OnSend { get; set; }

    public Task SendAsync(
        EmailMessage message,
        CancellationToken cancellationToken = default)
    {
        if (ExceptionToThrow is not null)
        {
            throw ExceptionToThrow;
        }

        SentMessages.Add(message);

        OnSend?.Invoke(message);

        return Task.CompletedTask;
    }
}

public sealed class FixedReferenceGenerator : IApplicationReferenceGenerator
{
    public const string Reference = "APP-2026-000001";

    public Task<string> GenerateAsync(CancellationToken ct = default) =>
        Task.FromResult(Reference);
}

public static class TestOptions
{
    public static IOptions<FileValidationSettings> ApplicantCvOptions()
    {
        var settings = new FileValidationSettings();
        settings.ApplicantCv.MaxFileSize = 10 * 1024 * 1024;
        settings.ApplicantCv.AllowedExtensions = new List<string> { ".pdf", ".doc", ".docx" };
        settings.ApplicantCv.AllowedContentTypes = new List<string>
        {
            "application/pdf",
            "application/msword",
            "application/vnd.openxmlformats-officedocument.wordprocessingml.document"
        };

        return Options.Create(settings);
    }
}
