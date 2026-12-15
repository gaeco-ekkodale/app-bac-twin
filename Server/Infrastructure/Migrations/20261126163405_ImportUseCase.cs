// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Gaeco.BacTwin.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class ImportUseCase : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_data_point_import_building_id",
                table: "data_point_import");

            migrationBuilder.AddColumn<Guid>(
                name: "use_case_id",
                table: "data_point_import",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.CreateIndex(
                name: "IX_data_point_import_use_case_id_building_id",
                table: "data_point_import",
                columns: new[] { "use_case_id", "building_id" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_data_point_import_use_case_id_building_id",
                table: "data_point_import");

            migrationBuilder.DropColumn(
                name: "use_case_id",
                table: "data_point_import");

            migrationBuilder.CreateIndex(
                name: "IX_data_point_import_building_id",
                table: "data_point_import",
                column: "building_id");
        }
    }
}
