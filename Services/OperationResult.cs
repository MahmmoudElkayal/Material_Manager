using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace ConstructionMaterialManager.Services
{
    /// <summary>
    /// Common read-only contract for operation results (LSP-compliant: both non-generic
    /// and generic results satisfy the same contract without hiding static factory members).
    /// </summary>
    public interface IOperationResult
    {
        bool Success { get; }
        string ErrorMessage { get; }
        IReadOnlyList<string> Warnings { get; }
    }

    public interface IOperationResult<out T> : IOperationResult
    {
        T? Data { get; }
    }

    /// <summary>
    /// Immutable result of an operation that can succeed or fail with a user-facing message.
    /// </summary>
    public sealed class OperationResult : IOperationResult
    {
        private static readonly IReadOnlyList<string> EmptyWarnings = Array.Empty<string>();

        private OperationResult(bool success, string errorMessage, IReadOnlyList<string> warnings)
        {
            Success = success;
            ErrorMessage = errorMessage;
            Warnings = warnings;
        }

        public bool Success { get; }

        public string ErrorMessage { get; }

        public IReadOnlyList<string> Warnings { get; }

        public static OperationResult Ok(IEnumerable<string>? warnings = null)
        {
            return new OperationResult(true, string.Empty, FreezeWarnings(warnings));
        }

        public static OperationResult Fail(string errorMessage, IEnumerable<string>? warnings = null)
        {
            return new OperationResult(false, errorMessage ?? string.Empty, FreezeWarnings(warnings));
        }

        internal static IReadOnlyList<string> FreezeWarnings(IEnumerable<string>? warnings)
        {
            if (warnings is null)
                return EmptyWarnings;

            var list = new List<string>(warnings);
            return list.Count == 0 ? EmptyWarnings : new ReadOnlyCollection<string>(list);
        }
    }

    /// <summary>
    /// Immutable operation result carrying a non-null payload on success.
    /// </summary>
    public sealed class OperationResult<T> : IOperationResult<T>
    {
        private OperationResult(bool success, T? data, string errorMessage, IReadOnlyList<string> warnings)
        {
            Success = success;
            Data = data;
            ErrorMessage = errorMessage;
            Warnings = warnings;
        }

        public bool Success { get; }

        public T? Data { get; }

        public string ErrorMessage { get; }

        public IReadOnlyList<string> Warnings { get; }

        public static OperationResult<T> Ok(T data, IEnumerable<string>? warnings = null)
        {
            ArgumentNullException.ThrowIfNull(data);
            return new OperationResult<T>(
                true,
                data,
                string.Empty,
                OperationResult.FreezeWarnings(warnings));
        }

        public static OperationResult<T> Fail(string errorMessage, IEnumerable<string>? warnings = null)
        {
            return new OperationResult<T>(
                false,
                default,
                errorMessage ?? string.Empty,
                OperationResult.FreezeWarnings(warnings));
        }
    }
}
