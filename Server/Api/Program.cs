// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

using Gaeco.BacTwin.Api.Extensions;
using Gaeco.BacTwin.Api.Hubs;
using Gaeco.BacTwin.Api.Messaging;
using Gaeco.BacTwin.Api.Options;
using Gaeco.BacTwin.Api.Services;
using Gaeco.BacTwin.Domain.Graph;
using Gaeco.BacTwin.Domain.Repositories;
using Gaeco.BacTwin.Infrastructure;
using Gaeco.BacTwin.Infrastructure.Repositories;
using FastEndpoints;
using FastEndpoints.Swagger;
using Gaeco.Graph.Projection;
using Gaeco.UseCase.Projection;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Serilog;

var builder = WebApplication.CreateBuilder(args);

builder.Host.UseSerilog((context, logger) => logger
    .ReadFrom.Configuration(context.Configuration)
    .Enrich.FromLogContext()
    .WriteTo.Console(outputTemplate: "[{Timestamp:HH:mm:ss} {Level:u3}] {SourceContext}: {Message:lj}{NewLine}{Exception}"));

builder.Services.AddOptions<PostgresOptions>().Bind(builder.Configuration.GetSection(PostgresOptions.SectionName)).ValidateDataAnnotations().ValidateOnStart();
// The service's own Keycloak client: the Kafka login and the audience of the user tokens it accepts.
var testing = builder.Environment.IsEnvironment("Testing");
var clientId = testing ? builder.Configuration[AppClient.IdKey] ?? "app-bac-twin" : AppClient.Id(builder.Configuration);
var clientSecret = testing ? builder.Configuration[AppClient.SecretKey] : AppClient.Secret(builder.Configuration);

builder.Services.AddOptions<KeycloakOptions>().Bind(builder.Configuration.GetSection(KeycloakOptions.SectionName))
    .Configure(o => o.ClientId = clientId).ValidateDataAnnotations().ValidateOnStart();
builder.Services.AddOptions<KafkaOptions>().Bind(builder.Configuration.GetSection(KafkaOptions.SectionName))
    .Configure(o =>
    {
        o.ClientId = clientId;
        o.ClientSecret = clientSecret;
    })
    .ValidateDataAnnotations().ValidateOnStart();
var kafka = builder.Configuration.GetSection(KafkaOptions.SectionName).Get<KafkaOptions>() ?? new KafkaOptions();
kafka.ClientId = clientId;
kafka.ClientSecret = clientSecret;
// The use case of a request (UseCaseScopeMiddleware) or of a graph handler: one assigned to the app.
builder.Services.AddScoped<GraphScope>();
builder.Services.AddSingleton<AssignedUseCases>();

var vocabulary = new GraphVocabulary();
builder.Configuration.GetSection(GraphVocabulary.SectionName).Bind(vocabulary);
builder.Services.AddSingleton(vocabulary);

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddPostgres();
builder.Services.AddScoped<IProjectionRepository, ProjectionRepository>();
builder.Services.AddScoped<IAuditRepository, AuditRepository>();
builder.Services.AddScoped<IOperatorSpecRepository, OperatorSpecRepository>();
builder.Services.AddScoped<IImportRepository, ImportRepository>();

builder.Services.AddSingleton<IGraphWriter, GraphWriter>();
builder.Services.AddScoped<BuildingReadService>();
builder.Services.AddScoped<LocationService>();
builder.Services.AddScoped<OperatorSpecService>();
builder.Services.AddScoped<DataPointService>();
builder.Services.AddScoped<ImportService>();

// The names of the use cases; the graph of the use cases assigned to the app's client.
builder.Services.AddUseCaseProjection<BactwinDbContext>(o =>
{
    o.ConsumerGroup = kafka.IdFor("usecase");
    o.BootstrapServers = kafka.Address;
    o.ConfigureKafka = kafka.ApplyLogin;
});
builder.Services.AddGraphProjection<BactwinDbContext>(o =>
{
    o.ConsumerGroup = kafka.IdFor("graph");
    o.BootstrapServers = kafka.Address;
    o.ConfigureKafka = kafka.ApplyLogin;
});
builder.Services.AddGraphProjectionHandler<DataPointCleanup>();

builder.Services.AddSignalR();
builder.Services.AddSingleton<ConsumptionProgress>();
builder.Services.AddHostedService<ProgressBroadcastWorker>();

builder.Services.AddFastEndpoints();
// Enums as names in requests and responses (severity, Orts-BAS source, Gewerk format, ...).
builder.Services.ConfigureHttpJsonOptions(o => o.SerializerOptions.Converters.Add(new System.Text.Json.Serialization.JsonStringEnumConverter()));
if (builder.Environment.IsDevelopment())
    builder.Services.SwaggerDocument(o =>
    {
        o.ShortSchemaNames = true;
        o.DocumentSettings = s => s.Title = "BACtwin Service";
    });

builder.Services.AddCors(options => options.AddDefaultPolicy(policy => policy.AllowAnyOrigin().AllowAnyMethod().AllowAnyHeader()));
builder.Services.AddKeycloakAuthentication(builder.Environment);
builder.Services.AddHealthChecks();

var app = builder.Build();

var forwarded = new ForwardedHeadersOptions { ForwardedHeaders = ForwardedHeaders.XForwardedHost | ForwardedHeaders.XForwardedProto };
forwarded.KnownIPNetworks.Clear();
forwarded.KnownProxies.Clear();
app.UseForwardedHeaders(forwarded);

app.UseSerilogRequestLogging();
app.UseCors();
app.UseAuthentication();
app.UseAuthorization();
app.UseMiddleware<UseCaseScopeMiddleware>();

var requireAuthentication = app.Services.GetRequiredService<IOptions<KeycloakOptions>>().Value.RequireAuthentication;
app.UseFastEndpoints(c =>
{
    c.Endpoints.RoutePrefix = "api";
    c.Endpoints.ShortNames = true;
    c.Errors.UseProblemDetails();
    c.Serializer.Options.Converters.Add(new System.Text.Json.Serialization.JsonStringEnumConverter());
    c.Endpoints.Configurator = ep =>
    {
        if (!requireAuthentication)
            ep.AllowAnonymous();
    };
});

if (app.Environment.IsDevelopment())
    app.UseSwaggerGen();

app.MapHealthChecks("/health").AllowAnonymous();
// Anonymous by design, see ProgressHub.
app.MapHub<ProgressHub>("/hubs/progress");

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<BactwinDbContext>();
    if (app.Environment.IsEnvironment("Testing"))
        await db.Database.EnsureCreatedAsync();
    else
        await db.Database.MigrateAsync();
}

await app.RunAsync();

public partial class Program;
