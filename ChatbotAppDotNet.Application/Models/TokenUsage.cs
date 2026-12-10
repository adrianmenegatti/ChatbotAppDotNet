namespace ChatbotAppDotNet.Application.Models;

public sealed record TokenUsage(long? InputTokens, long? OutputTokens, long? TotalTokens)
{
    public static TokenUsage? FromCounts(long? input, long? output, long? total)
    {
        // Missing counts are not zero. Infer total only when both components were reported.
        input = input >= 0 ? input : null;
        output = output >= 0 ? output : null;
        total = total >= 0 ? total : input.HasValue && output.HasValue ? checked(input.Value + output.Value) : null;
        return input is null && output is null && total is null ? null : new(input, output, total);
    }
}

public sealed record ChatResult(string Text, TokenUsage? Usage = null);
public sealed record GeneratedImageResult(ChatImage Image, TokenUsage? Usage = null);
