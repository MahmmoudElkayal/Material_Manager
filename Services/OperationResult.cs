using System.Collections.Generic;

namespace ConstructionMaterialManager.Services
{
    /// <summary>
    /// Result of an operation that can either succeed or fail with a message.
    /// Failures never surface UI dialogs; callers decide how to present the message.
    /// </summary>
    public class OperationResult
    {
        public bool Success { get; init; }

        public string ErrorMessage { get; init; } = string.Empty;

        public List<string> Warnings { get; init; } = new List<string>();

        public static OperationResult Ok(IEnumerable<string>? warnings = null)
        {
            return new OperationResult
            {
                Success = true,
                Warnings = warnings is null ? new List<string>() : new List<string>(warnings)
            };
        }

        public static OperationResult Fail(string errorMessage, IEnumerable<string>? warnings = null)
        {
            return new OperationResult
            {
                Success = false,
                ErrorMessage = errorMessage ?? string.Empty,
                Warnings = warnings is null ? new List<string>() : new List<string>(warnings)
            };
        }
    }

    /// <summary>
    /// Operation result that carries a payload on success.
    /// </summary>
    public class OperationResult<T> : OperationResult
    {
        public T? Data { get; init; }

        public static OperationResult<T> Ok(T data, IEnumerable<string>? warnings = null)
        {
            return new OperationResult<T>
            {
                Success = true,
                Data = data,
                Warnings = warnings is null ? new List<string>() : new List<string>(warnings)
            };
        }

        public new static OperationResult<T> Fail(string errorMessage, IEnumerable<string>? warnings = null)
        {
            return new OperationResult<T>
            {
                Success = false,
                ErrorMessage = errorMessage ?? string.Empty,
                Warnings = warnings is null ? new List<string>() : new List<string>(warnings)
            };
        }
    }
}
