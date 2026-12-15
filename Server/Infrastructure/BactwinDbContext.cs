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
using Gaeco.Graph.Projection;
using Gaeco.UseCase.Projection;
using Microsoft.EntityFrameworkCore;

namespace Gaeco.BacTwin.Infrastructure;

/// <summary>
/// The app database: the projections of the use cases and of the graph (tables <c>usecase_*</c>,
/// <c>graph_*</c>, written only by the packages) and the app's own data.
/// </summary>
public class BactwinDbContext(DbContextOptions<BactwinDbContext> options) : DbContext(options)
{
    /// <summary>The table prefix of the graph projection.</summary>
    public const string GraphTablePrefix = "graph_";

    public DbSet<OperatorSpecRecord> OperatorSpecs => Set<OperatorSpecRecord>();

    public DbSet<DataPointAudit> Audits => Set<DataPointAudit>();

    public DbSet<DataPointImport> Imports => Set<DataPointImport>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyUseCaseProjection(tablePrefix: "usecase_");
        modelBuilder.ApplyGraphProjection(tablePrefix: GraphTablePrefix);

        var spec = modelBuilder.Entity<OperatorSpecRecord>();
        spec.ToTable("operator_spec");
        spec.HasKey(s => s.PortfolioKey);
        spec.Property(s => s.PortfolioKey).HasColumnName("portfolio_key");
        spec.Property(s => s.Json).HasColumnName("json").HasColumnType("jsonb");
        spec.Property(s => s.UpdatedBy).HasColumnName("updated_by");
        spec.Property(s => s.UpdatedAt).HasColumnName("updated_at");

        var audit = modelBuilder.Entity<DataPointAudit>();
        audit.ToTable("data_point_audit");
        audit.HasKey(a => a.Id);
        audit.Property(a => a.Id).HasColumnName("id").UseIdentityAlwaysColumn();
        audit.Property(a => a.TargetId).HasColumnName("target_id");
        audit.Property(a => a.NodeId).HasColumnName("node_id");
        audit.Property(a => a.PreviousNodeId).HasColumnName("previous_node_id");
        audit.Property(a => a.Bas).HasColumnName("bas");
        audit.Property(a => a.Status).HasColumnName("status");
        audit.Property(a => a.EventCount).HasColumnName("event_count");
        audit.Property(a => a.WarningCount).HasColumnName("warning_count");
        audit.Property(a => a.Actor).HasColumnName("actor");
        audit.Property(a => a.CreatedAt).HasColumnName("created_at");
        audit.HasIndex(a => a.NodeId);

        var import = modelBuilder.Entity<DataPointImport>();
        import.ToTable("data_point_import");
        import.HasKey(i => i.Id);
        import.Property(i => i.Id).HasColumnName("id");
        import.Property(i => i.UseCaseId).HasColumnName("use_case_id");
        import.Property(i => i.BuildingId).HasColumnName("building_id");
        import.Property(i => i.FileName).HasColumnName("file_name");
        import.Property(i => i.RowCount).HasColumnName("row_count");
        import.Property(i => i.SavedCount).HasColumnName("saved_count");
        import.Property(i => i.FailedCount).HasColumnName("failed_count");
        import.Property(i => i.Actor).HasColumnName("actor");
        import.Property(i => i.CreatedAt).HasColumnName("created_at");
        import.Property(i => i.RevokedAt).HasColumnName("revoked_at");
        import.HasIndex(i => new { i.UseCaseId, i.BuildingId });
        import.HasMany(i => i.Items).WithOne().HasForeignKey(x => x.ImportId).OnDelete(DeleteBehavior.Cascade);

        var item = modelBuilder.Entity<DataPointImportItem>();
        item.ToTable("data_point_import_item");
        item.HasKey(x => x.Id);
        item.Property(x => x.Id).HasColumnName("id").UseIdentityAlwaysColumn();
        item.Property(x => x.ImportId).HasColumnName("import_id");
        item.Property(x => x.Row).HasColumnName("row");
        item.Property(x => x.TargetId).HasColumnName("target_id");
        item.Property(x => x.NodeId).HasColumnName("node_id");
        item.Property(x => x.Bas).HasColumnName("bas");
        item.Property(x => x.Status).HasColumnName("status");
        item.HasIndex(x => x.NodeId);
    }
}
