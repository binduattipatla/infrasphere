using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace InfraSphere.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddVendors : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "vendors",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    trade = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    status = table.Column<short>(type: "smallint", nullable: false),
                    email = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    phone = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    website = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    address_line1 = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    city = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    country = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    tax_number = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    insurance_provider = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    insurance_policy_number = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    insurance_expires_on = table.Column<DateOnly>(type: "date", nullable: true),
                    notes = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    created_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_vendors", x => x.id);
                    table.CheckConstraint("ck_vendors_status_range", "status BETWEEN 0 AND 3");
                });

            migrationBuilder.CreateTable(
                name: "contracts",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    vendor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    reference = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    title = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    scope = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    site_id = table.Column<Guid>(type: "uuid", nullable: true),
                    starts_on = table.Column<DateOnly>(type: "date", nullable: false),
                    ends_on = table.Column<DateOnly>(type: "date", nullable: false),
                    renewal_notice_days = table.Column<int>(type: "integer", nullable: false),
                    value = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    currency_code = table.Column<string>(type: "character(3)", fixedLength: true, maxLength: 3, nullable: true),
                    terminated_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    termination_reason = table.Column<string>(type: "character varying(400)", maxLength: 400, nullable: true),
                    created_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_contracts", x => x.id);
                    table.CheckConstraint("ck_contracts_dates_ordered", "ends_on >= starts_on");
                    table.CheckConstraint("ck_contracts_renewal_notice_non_negative", "renewal_notice_days >= 0");
                    table.CheckConstraint("ck_contracts_value_has_currency", "value IS NULL OR currency_code IS NOT NULL");
                    table.CheckConstraint("ck_contracts_value_non_negative", "value IS NULL OR value >= 0");
                    table.ForeignKey(
                        name: "fk_contracts_site",
                        column: x => x.site_id,
                        principalTable: "sites",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_contracts_vendor",
                        column: x => x.vendor_id,
                        principalTable: "vendors",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "vendor_contacts",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    vendor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    email = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    phone = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    job_title = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: true),
                    is_primary = table.Column<bool>(type: "boolean", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    created_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_vendor_contacts", x => x.id);
                    table.ForeignKey(
                        name: "fk_vendor_contacts_user",
                        column: x => x.user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "fk_vendor_contacts_vendor",
                        column: x => x.vendor_id,
                        principalTable: "vendors",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "vendor_evaluations",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    vendor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    period_start = table.Column<DateOnly>(type: "date", nullable: false),
                    period_end = table.Column<DateOnly>(type: "date", nullable: false),
                    quality_score = table.Column<int>(type: "integer", nullable: false),
                    timeliness_score = table.Column<int>(type: "integer", nullable: false),
                    cost_score = table.Column<int>(type: "integer", nullable: false),
                    safety_score = table.Column<int>(type: "integer", nullable: false),
                    comments = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    work_orders_completed = table.Column<int>(type: "integer", nullable: false),
                    work_orders_on_time = table.Column<int>(type: "integer", nullable: false),
                    evaluated_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    actor_email = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    evaluated_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_vendor_evaluations", x => x.id);
                    table.CheckConstraint("ck_vendor_evaluations_cost_score_range", "cost_score BETWEEN 1 AND 5");
                    table.CheckConstraint("ck_vendor_evaluations_on_time_within_completed", "work_orders_on_time <= work_orders_completed");
                    table.CheckConstraint("ck_vendor_evaluations_period_ordered", "period_end >= period_start");
                    table.CheckConstraint("ck_vendor_evaluations_quality_score_range", "quality_score BETWEEN 1 AND 5");
                    table.CheckConstraint("ck_vendor_evaluations_safety_score_range", "safety_score BETWEEN 1 AND 5");
                    table.CheckConstraint("ck_vendor_evaluations_timeliness_score_range", "timeliness_score BETWEEN 1 AND 5");
                    table.ForeignKey(
                        name: "fk_vendor_evaluations_evaluated_by",
                        column: x => x.evaluated_by_user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "fk_vendor_evaluations_vendor",
                        column: x => x.vendor_id,
                        principalTable: "vendors",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "service_level_agreements",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    contract_id = table.Column<Guid>(type: "uuid", nullable: false),
                    priority = table.Column<short>(type: "smallint", nullable: false),
                    response_minutes = table.Column<int>(type: "integer", nullable: false),
                    resolution_minutes = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_service_level_agreements", x => x.id);
                    table.CheckConstraint("ck_service_level_agreements_priority_range", "priority BETWEEN 0 AND 3");
                    table.CheckConstraint("ck_service_level_agreements_resolution_after_response", "resolution_minutes >= response_minutes");
                    table.CheckConstraint("ck_service_level_agreements_response_positive", "response_minutes > 0");
                    table.ForeignKey(
                        name: "fk_service_level_agreements_contract",
                        column: x => x.contract_id,
                        principalTable: "contracts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_contracts_reference",
                table: "contracts",
                column: "reference",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_contracts_site_id",
                table: "contracts",
                column: "site_id");

            migrationBuilder.CreateIndex(
                name: "ix_contracts_vendor_id_ends_on",
                table: "contracts",
                columns: new[] { "vendor_id", "ends_on" });

            migrationBuilder.CreateIndex(
                name: "ix_service_level_agreements_contract_id_priority",
                table: "service_level_agreements",
                columns: new[] { "contract_id", "priority" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_vendor_contacts_user_id",
                table: "vendor_contacts",
                column: "user_id",
                unique: true,
                filter: "user_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_vendor_contacts_vendor_id",
                table: "vendor_contacts",
                column: "vendor_id");

            migrationBuilder.CreateIndex(
                name: "ix_vendor_evaluations_evaluated_by_user_id",
                table: "vendor_evaluations",
                column: "evaluated_by_user_id");

            migrationBuilder.CreateIndex(
                name: "ix_vendor_evaluations_vendor_id_period_end",
                table: "vendor_evaluations",
                columns: new[] { "vendor_id", "period_end" });

            migrationBuilder.CreateIndex(
                name: "ix_vendors_code",
                table: "vendors",
                column: "code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_vendors_insurance_expires_on",
                table: "vendors",
                column: "insurance_expires_on",
                filter: "insurance_expires_on IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_vendors_status",
                table: "vendors",
                column: "status");

            migrationBuilder.AddForeignKey(
                name: "fk_work_orders_assigned_vendor",
                table: "work_orders",
                column: "assigned_vendor_id",
                principalTable: "vendors",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_work_orders_assigned_vendor",
                table: "work_orders");

            migrationBuilder.DropTable(
                name: "service_level_agreements");

            migrationBuilder.DropTable(
                name: "vendor_contacts");

            migrationBuilder.DropTable(
                name: "vendor_evaluations");

            migrationBuilder.DropTable(
                name: "contracts");

            migrationBuilder.DropTable(
                name: "vendors");
        }
    }
}
