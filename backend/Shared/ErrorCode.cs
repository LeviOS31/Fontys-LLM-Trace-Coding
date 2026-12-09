namespace Shared;

public enum ErrorCode
{
    ValidationError,
    DatabaseError,
    NoChanges,
    EntityNotFound,
    NoPermission,
    Unauthorized,
    FileReadError,
    InvalidRequest,
    UnsupportedFileType,
    ProjectVersionNameAlreadyExists,
    LlmError,
    NoOpenCodes,
    LlmConfigError,
    InvalidOperation,
    LlmUnavailable, // the LLM server could not be reached
    LlmTimeout, // the LLM did not answer in time
    LlmModelNotFound, // the configured model is not available on the LLM server
    LlmRateLimited, // the LLM provider answered 429 Too Many Requests
}
