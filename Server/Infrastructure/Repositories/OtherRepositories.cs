// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

using Gaeco.BacTwin.Domain.Models;
using Gaeco.BacTwin.Domain.Repositories;
using Microsoft.EntityFrameworkCore;

namespace Gaeco.BacTwin.Infrastructure.Repositories;

public class AuditRepository(BactwinDbContext db) : IAuditRepository
{
    public async Task AddRangeAsync(IReadOnlyCollection<DataPointAudit> audits, CancellationToken cancellationToken = default)
    {
        if (audits.Count == 0)
            return;
        db.Audits.AddRange(audits);
        await db.SaveChangesAsync(cancellationToken);
    }
}

public class ImportRepository(BactwinDbContext db) : IImportRepository
{
    public async Task AddAsync(DataPointImport import, CancellationToken cancellationToken = default)
    {
        db.Imports.Add(import);
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<DataPointImport>> GetAllAsync(Guid useCaseId, Guid? buildingId, CancellationToken cancellationToken = default) =>
        await db.Imports.AsNoTracking().Include(i => i.Items)
            .Where(i => i.UseCaseId == useCaseId && (buildingId == null || i.BuildingId == buildingId))
            .OrderByDescending(i => i.CreatedAt)
            .ToListAsync(cancellationToken);

    public Task<DataPointImport?> GetAsync(Guid id, CancellationToken cancellationToken = default) =>
        db.Imports.AsNoTracking().Include(i => i.Items).FirstOrDefaultAsync(i => i.Id == id, cancellationToken);

    public async Task MarkRevokedAsync(Guid id, DateTimeOffset at, CancellationToken cancellationToken = default) =>
        await db.Imports.Where(i => i.Id == id).ExecuteUpdateAsync(u => u.SetProperty(i => i.RevokedAt, at), cancellationToken);
}

public class OperatorSpecRepository(BactwinDbContext db) : IOperatorSpecRepository
{
    public Task<OperatorSpecRecord?> GetAsync(string portfolioKey, CancellationToken cancellationToken = default) =>
        db.OperatorSpecs.AsNoTracking().FirstOrDefaultAsync(s => s.PortfolioKey == portfolioKey, cancellationToken);

    public async Task<IReadOnlyList<OperatorSpecRecord>> GetAllAsync(CancellationToken cancellationToken = default) =>
        await db.OperatorSpecs.AsNoTracking().OrderBy(s => s.PortfolioKey).ToListAsync(cancellationToken);

    public async Task SaveAsync(OperatorSpecRecord record, CancellationToken cancellationToken = default)
    {
        var stored = await db.OperatorSpecs.FindAsync([record.PortfolioKey], cancellationToken);
        if (stored is null)
        {
            stored = new OperatorSpecRecord { PortfolioKey = record.PortfolioKey };
            db.OperatorSpecs.Add(stored);
        }

        stored.Json = record.Json;
        stored.UpdatedBy = record.UpdatedBy;
        stored.UpdatedAt = record.UpdatedAt;
        await db.SaveChangesAsync(cancellationToken);
    }
}
