using System.Diagnostics;
using Microsoft.AspNetCore.Http;
using Platform.ServiceDefaults;

namespace Platform.EventBus;

public interface ICorrelationIdProvider { string Current { get; } }

public sealed class HttpCorrelationIdProvider(IHttpContextAccessor accessor) : ICorrelationIdProvider
{
    public string Current
    {
        get
        {
            var ctx = accessor.HttpContext;
            if (ctx?.Items[CorrelationIdMiddleware.ContextItemKey] is string s && s.Length > 0) return s;
            var header = ctx?.Request.Headers[CorrelationIdMiddleware.HeaderName].FirstOrDefault();
            if (!string.IsNullOrWhiteSpace(header)) return header;
            return Activity.Current?.TraceId.ToString() ?? Guid.NewGuid().ToString();
        }
    }
}