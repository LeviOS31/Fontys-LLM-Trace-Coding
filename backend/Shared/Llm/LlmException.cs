namespace Shared.Llm;

/// <summary>An LLM call failed for a known reason, carried as an <see cref="Shared.ErrorCode"/>.</summary>
public sealed class LlmException(ErrorCode errorCode, string message, Exception? innerException = null)
    : Exception(message, innerException)
{
    public ErrorCode ErrorCode { get; } = errorCode;
}

public static class LlmErrors
{
    /// <summary>
    /// The error code to report for an exception thrown by an LLM call: the specific reason when it is known
    /// (server unreachable, timeout, model missing), otherwise <see cref="ErrorCode.LlmError"/>.
    /// </summary>
    public static ErrorCode ToErrorCode(Exception exception) =>
        exception is LlmException llmException ? llmException.ErrorCode : ErrorCode.LlmError;
}
