// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

using Gaeco.BacTwin.Api.Services;
using Gaeco.BacTwin.Domain.Graph;

namespace Gaeco.BacTwin.Api.Extensions;

/// <summary>
/// Sets the request's <see cref="GraphScope"/> from the header <see cref="AssignedUseCases.Header"/> (or the only
/// use case assigned), and answers a <see cref="UseCaseUnavailableException"/> as ProblemDetails.
/// </summary>
public sealed class UseCaseScopeMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext context, GraphScope scope, AssignedUseCases useCases)
    {
        var header = context.Request.Headers[AssignedUseCases.Header].ToString();
        Guid? requested = Guid.TryParse(header, out var id) ? id : null;
        var choice = header.Length > 0 && requested is null
            ? UseCaseChoice.Fail(400, $"{AssignedUseCases.Header} ist keine Use-Case-Id.")
            : useCases.Choose(requested);
        if (choice.UseCaseId is { } useCaseId)
            scope.Use(useCaseId);
        else
            scope.Unavailable(choice.StatusCode, choice.Problem!);

        try
        {
            await next(context);
        }
        catch (UseCaseUnavailableException ex) when (!context.Response.HasStarted)
        {
            await Results.Problem(detail: ex.Message, statusCode: ex.StatusCode).ExecuteAsync(context);
        }
    }
}
