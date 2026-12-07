using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace Micro_ERP.Filters;

/// <summary>
/// Adds conservative anti-caching headers to responses that can contain
/// sensitive employee/payroll data. Applied only to the specific
/// controllers/actions that expose that data; it is intentionally not a
/// global response filter.
/// </summary>
[AttributeUsage(
    AttributeTargets.Class | AttributeTargets.Method,
    AllowMultiple = false,
    Inherited = true)]
public sealed class NoStoreAttribute : ActionFilterAttribute
{
    public override void OnResultExecuting(
        ResultExecutingContext context)
    {
        var headers = context.HttpContext.Response.Headers;

        headers["Cache-Control"] =
            "no-store, no-cache, must-revalidate, max-age=0";
        headers["Pragma"] = "no-cache";
        headers["Expires"] = "0";

        base.OnResultExecuting(context);
    }
}
