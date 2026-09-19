using MicroERP.Application.Common.Models;
using Microsoft.AspNetCore.Http;
using System.IO;

namespace MicroERP.Application.Common.Files.Interfaces;

public interface IFileStorageService
{
    Task<Result<string>> SaveFileAsync(
        IFormFile file,
        string folder,
        CancellationToken cancellationToken = default);

    Task<Result> DeleteFileAsync(
        string filePath,
        CancellationToken cancellationToken = default);

    Task<Result<FileStreamResult>> GetFileAsync(
        string filePath,
        CancellationToken cancellationToken = default);
}

public record FileStreamResult(
    Stream Stream,
    string ContentType,
    string FileName
);