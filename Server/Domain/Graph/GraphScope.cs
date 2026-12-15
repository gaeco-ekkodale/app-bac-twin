// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

namespace Gaeco.BacTwin.Domain.Graph;

/// <summary>
/// The use case a request or a graph handler works in (scoped): one of the use cases assigned to the app,
/// chosen in the app or the only one assigned.
/// </summary>
public sealed class GraphScope
{
    private Guid? _useCaseId;
    private (int StatusCode, string Message) _missing = (400, "Kein Use Case gewählt.");

    /// <summary>The use case; throws <see cref="UseCaseUnavailableException"/> when none could be chosen.</summary>
    public Guid UseCaseId => _useCaseId ?? throw new UseCaseUnavailableException(_missing.StatusCode, _missing.Message);

    public void Use(Guid useCaseId) => _useCaseId = useCaseId;

    /// <summary>No use case: <see cref="UseCaseId"/> throws with this status and message.</summary>
    public void Unavailable(int statusCode, string message)
    {
        _useCaseId = null;
        _missing = (statusCode, message);
    }
}

/// <summary>The use case of a request is not chosen or not assigned to the app.</summary>
public sealed class UseCaseUnavailableException(int statusCode, string message) : Exception(message)
{
    public int StatusCode { get; } = statusCode;
}
