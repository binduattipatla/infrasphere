using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace InfraSphere.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddMaintenance : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "maintenance_plans",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    instructions = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    site_id = table.Column<Guid>(type: "uuid", nullable: false),
                    asset_id = table.Column<Guid>(type: "uuid", nullable: true),
                    category_id = table.Column<Guid>(type: "uuid", nullable: true),
                    interval_unit = table.Column<short>(type: "smallint", nullable: false),
                    interval_value = table.Column<int>(type: "integer", nullable: false),
                    next_due_on = table.Column<DateOnly>(type: "date", nullable: false),
                    lead_days = table.Column<int>(type: "integer", nullable: false),
                    priority = table.Column<short>(type: "smallint", nullable: false),
                    estimated_minutes = table.Column<int>(type: "integer", nullable: true),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    last_generated_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    created_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_maintenance_plans", x => x.id);
                    table.CheckConstraint("ck_maintenance_plans_interval_positive", "interval_value > 0");
                    table.CheckConstraint("ck_maintenance_plans_interval_unit_range", "interval_unit BETWEEN 0 AND 3");
                    table.CheckConstraint("ck_maintenance_plans_lead_days_non_negative", "lead_days >= 0");
                    table.CheckConstraint("ck_maintenance_plans_one_target", "(asset_id IS NULL) <> (category_id IS NULL)");
                    table.CheckConstraint("ck_maintenance_plans_priority_range", "priority BETWEEN 0 AND 3");
                    table.ForeignKey(
                        name: "fk_maintenance_plans_asset",
                        column: x => x.asset_id,
                        principalTable: "assets",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_maintenance_plans_category",
                        column: x => x.category_id,
                        principalTable: "asset_categories",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_maintenance_plans_site",
                        column: x => x.site_id,
                        principalTable: "sites",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "maintenance_tasks",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    maintenance_plan_id = table.Column<Guid>(type: "uuid", nullable: false),
                    sequence = table.Column<int>(type: "integer", nullable: false),
                    description = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_maintenance_tasks", x => x.id);
                    table.ForeignKey(
                        name: "fk_maintenance_tasks_plan",
                        column: x => x.maintenance_plan_id,
                        principalTable: "maintenance_plans",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "work_orders",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    number = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    type = table.Column<short>(type: "smallint", nullable: false),
                    priority = table.Column<short>(type: "smallint", nullable: false),
                    status = table.Column<short>(type: "smallint", nullable: false),
                    title = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    description = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    site_id = table.Column<Guid>(type: "uuid", nullable: false),
                    asset_id = table.Column<Guid>(type: "uuid", nullable: true),
                    location_id = table.Column<Guid>(type: "uuid", nullable: true),
                    requested_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    assigned_to_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    assigned_vendor_id = table.Column<Guid>(type: "uuid", nullable: true),
                    due_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    estimated_cost = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    currency_code = table.Column<string>(type: "character(3)", fixedLength: true, maxLength: 3, nullable: true),
                    maintenance_plan_id = table.Column<Guid>(type: "uuid", nullable: true),
                    planned_for = table.Column<DateOnly>(type: "date", nullable: true),
                    service_request_id = table.Column<Guid>(type: "uuid", nullable: true),
                    approved_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    approved_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    assigned_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    started_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    completed_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    completed_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    completion_notes = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    verified_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    verified_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    closed_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    cancelled_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    cancellation_reason = table.Column<string>(type: "character varying(400)", maxLength: 400, nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    created_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_work_orders", x => x.id);
                    table.CheckConstraint("ck_work_orders_cancelled_has_date", "status <> 8 OR cancelled_at_utc IS NOT NULL");
                    table.CheckConstraint("ck_work_orders_completed_has_date", "status NOT IN (5, 6, 7) OR completed_at_utc IS NOT NULL");
                    table.CheckConstraint("ck_work_orders_cost_has_currency", "estimated_cost IS NULL OR currency_code IS NOT NULL");
                    table.CheckConstraint("ck_work_orders_estimated_cost_non_negative", "estimated_cost IS NULL OR estimated_cost >= 0");
                    table.CheckConstraint("ck_work_orders_plan_has_date", "(maintenance_plan_id IS NULL) = (planned_for IS NULL)");
                    table.CheckConstraint("ck_work_orders_priority_range", "priority BETWEEN 0 AND 3");
                    table.CheckConstraint("ck_work_orders_status_range", "status BETWEEN 0 AND 8");
                    table.CheckConstraint("ck_work_orders_type_range", "type BETWEEN 0 AND 3");
                    table.ForeignKey(
                        name: "fk_work_orders_approved_by",
                        column: x => x.approved_by_user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "fk_work_orders_asset",
                        column: x => x.asset_id,
                        principalTable: "assets",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_work_orders_assigned_to",
                        column: x => x.assigned_to_user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "fk_work_orders_completed_by",
                        column: x => x.completed_by_user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "fk_work_orders_location_same_site",
                        columns: x => new { x.location_id, x.site_id },
                        principalTable: "locations",
                        principalColumns: new[] { "id", "site_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_work_orders_maintenance_plan",
                        column: x => x.maintenance_plan_id,
                        principalTable: "maintenance_plans",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_work_orders_requested_by",
                        column: x => x.requested_by_user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "fk_work_orders_site",
                        column: x => x.site_id,
                        principalTable: "sites",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_work_orders_verified_by",
                        column: x => x.verified_by_user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "work_order_approvals",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    work_order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    decision = table.Column<short>(type: "smallint", nullable: false),
                    amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    notes = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    decided_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    actor_email = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    decided_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_work_order_approvals", x => x.id);
                    table.CheckConstraint("ck_work_order_approvals_decision_range", "decision BETWEEN 0 AND 1");
                    table.ForeignKey(
                        name: "fk_work_order_approvals_decided_by",
                        column: x => x.decided_by_user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "fk_work_order_approvals_work_order",
                        column: x => x.work_order_id,
                        principalTable: "work_orders",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "work_order_logs",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    work_order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    type = table.Column<short>(type: "smallint", nullable: false),
                    created_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    created_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    actor_email = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    notes = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    labour_minutes = table.Column<int>(type: "integer", nullable: true),
                    part_description = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    quantity = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: true),
                    unit_cost = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    cost = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    from_status = table.Column<short>(type: "smallint", nullable: true),
                    to_status = table.Column<short>(type: "smallint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_work_order_logs", x => x.id);
                    table.CheckConstraint("ck_work_order_logs_cost_non_negative", "cost IS NULL OR cost >= 0");
                    table.CheckConstraint("ck_work_order_logs_labour_positive", "labour_minutes IS NULL OR labour_minutes > 0");
                    table.CheckConstraint("ck_work_order_logs_type_range", "type BETWEEN 0 AND 4");
                    table.ForeignKey(
                        name: "fk_work_order_logs_created_by",
                        column: x => x.created_by_user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "fk_work_order_logs_work_order",
                        column: x => x.work_order_id,
                        principalTable: "work_orders",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "work_order_tasks",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    work_order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    sequence = table.Column<int>(type: "integer", nullable: false),
                    description = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    is_done = table.Column<bool>(type: "boolean", nullable: false),
                    done_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    done_by_user_id = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_work_order_tasks", x => x.id);
                    table.ForeignKey(
                        name: "fk_work_order_tasks_done_by",
                        column: x => x.done_by_user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "fk_work_order_tasks_work_order",
                        column: x => x.work_order_id,
                        principalTable: "work_orders",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_maintenance_plans_asset_id",
                table: "maintenance_plans",
                column: "asset_id");

            migrationBuilder.CreateIndex(
                name: "ix_maintenance_plans_category_id",
                table: "maintenance_plans",
                column: "category_id");

            migrationBuilder.CreateIndex(
                name: "ix_maintenance_plans_is_active_next_due_on",
                table: "maintenance_plans",
                columns: new[] { "is_active", "next_due_on" });

            migrationBuilder.CreateIndex(
                name: "ix_maintenance_plans_site_id",
                table: "maintenance_plans",
                column: "site_id");

            migrationBuilder.CreateIndex(
                name: "ix_maintenance_tasks_plan_id_sequence",
                table: "maintenance_tasks",
                columns: new[] { "maintenance_plan_id", "sequence" });

            migrationBuilder.CreateIndex(
                name: "ix_work_order_approvals_decided_by_user_id",
                table: "work_order_approvals",
                column: "decided_by_user_id");

            migrationBuilder.CreateIndex(
                name: "ix_work_order_approvals_work_order_id",
                table: "work_order_approvals",
                column: "work_order_id");

            migrationBuilder.CreateIndex(
                name: "ix_work_order_logs_created_by_user_id",
                table: "work_order_logs",
                column: "created_by_user_id");

            migrationBuilder.CreateIndex(
                name: "ix_work_order_logs_work_order_id_created_at_utc",
                table: "work_order_logs",
                columns: new[] { "work_order_id", "created_at_utc" });

            migrationBuilder.CreateIndex(
                name: "ix_work_order_tasks_done_by_user_id",
                table: "work_order_tasks",
                column: "done_by_user_id");

            migrationBuilder.CreateIndex(
                name: "ix_work_order_tasks_work_order_id_sequence",
                table: "work_order_tasks",
                columns: new[] { "work_order_id", "sequence" });

            migrationBuilder.CreateIndex(
                name: "ix_work_orders_approved_by_user_id",
                table: "work_orders",
                column: "approved_by_user_id");

            migrationBuilder.CreateIndex(
                name: "ix_work_orders_asset_id",
                table: "work_orders",
                column: "asset_id");

            migrationBuilder.CreateIndex(
                name: "ix_work_orders_assigned_to_status",
                table: "work_orders",
                columns: new[] { "assigned_to_user_id", "status" });

            migrationBuilder.CreateIndex(
                name: "ix_work_orders_assigned_vendor_id",
                table: "work_orders",
                column: "assigned_vendor_id");

            migrationBuilder.CreateIndex(
                name: "ix_work_orders_completed_by_user_id",
                table: "work_orders",
                column: "completed_by_user_id");

            migrationBuilder.CreateIndex(
                name: "ix_work_orders_location_id",
                table: "work_orders",
                columns: new[] { "location_id", "site_id" });

            migrationBuilder.CreateIndex(
                name: "ix_work_orders_number",
                table: "work_orders",
                column: "number",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_work_orders_plan_asset_planned_for",
                table: "work_orders",
                columns: new[] { "maintenance_plan_id", "asset_id", "planned_for" },
                unique: true,
                filter: "maintenance_plan_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_work_orders_requested_by_user_id",
                table: "work_orders",
                column: "requested_by_user_id");

            migrationBuilder.CreateIndex(
                name: "ix_work_orders_service_request_id",
                table: "work_orders",
                column: "service_request_id");

            migrationBuilder.CreateIndex(
                name: "ix_work_orders_site_id_status",
                table: "work_orders",
                columns: new[] { "site_id", "status" });

            migrationBuilder.CreateIndex(
                name: "ix_work_orders_verified_by_user_id",
                table: "work_orders",
                column: "verified_by_user_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "maintenance_tasks");

            migrationBuilder.DropTable(
                name: "work_order_approvals");

            migrationBuilder.DropTable(
                name: "work_order_logs");

            migrationBuilder.DropTable(
                name: "work_order_tasks");

            migrationBuilder.DropTable(
                name: "work_orders");

            migrationBuilder.DropTable(
                name: "maintenance_plans");
        }
    }
}
