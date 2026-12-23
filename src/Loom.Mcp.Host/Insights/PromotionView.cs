using Loom.Mcp.Core.Analysis;

namespace Loom.Mcp.Host.Insights;

/// <summary>A promotion check, or the reason there is none (Error).</summary>
public sealed record PromotionView(PromotionReadiness? Readiness, string? Error, DateTimeOffset? DataAsOf);
