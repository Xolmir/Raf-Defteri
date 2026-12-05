// SPDX-FileCopyrightText: 2026 Xolmir
// SPDX-License-Identifier: MIT

using RafDefteri.Contracts;

namespace RafDefteri.ClientSdk;

public sealed class RafDefteriApiException : Exception
{
    public int StatusCode { get; }
    public string ErrorCode { get; }
    public ApiProblemDetails? Problem { get; }

    public RafDefteriApiException(int statusCode, string errorCode, string message, ApiProblemDetails? problem = null)
        : base(message)
    {
        StatusCode = statusCode;
        ErrorCode = errorCode;
        Problem = problem;
    }
}

public sealed class ServerUnreachableException : Exception
{
    public ServerUnreachableException(string message, Exception inner) : base(message, inner)
    {
    }
}

public sealed record IdempotentResponse<T>(T Data, bool IsReplay);
