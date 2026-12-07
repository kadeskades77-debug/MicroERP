using System.Text.Json.Serialization;

namespace MicroERP.Application.Common.Models;

public class Result<T>
{
    public bool Success { get; set; }
    
    public string Message { get; set; } = string.Empty;

    public T? Data { get; set; }

    public bool RequiresConfirmation { get; set; }

    // Optional pagination metadata. These properties are omitted from the
    // response when not set so existing non-paged responses stay unchanged.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? TotalCount { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? PageNumber { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? PageSize { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? TotalPages =>
        TotalCount.HasValue && PageSize is > 0
            ? (int)Math.Ceiling((double)TotalCount.Value / PageSize.Value)
            : null;

    public static Result<T> Succeeded(
        T data,
        string message = "")
    {
        return new Result<T>
        {
            Success = true,
            Message = message,
            Data = data
        };
    }

    public static Result<T> ConfirmationRequired(
        T data,
        string message)
    {
        return new Result<T>
        {
            Success = true,
            Message = message,
            Data = data,
            RequiresConfirmation = true
        };
    }

    public static Result<T> Failure(
        string message)
    {
        return new Result<T>
        {
            Success = false,
            Message = message
        };
    }
    public Result ToResult()
    {
        return Success
            ? Result.Succeeded(Message)
            : Result.Failure(Message);
    }
}