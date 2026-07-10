using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace InfraSphere.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddAssetMaster : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "asset_categories",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    parent_category_id = table.Column<Guid>(type: "uuid", nullable: true),
                    code = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    name = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    description = table.Column<string>(type: "character varying(400)", maxLength: 400, nullable: true),
                    path = table.Column<string>(type: "character varying(400)", maxLength: 400, nullable: false),
                    depth = table.Column<int>(type: "integer", nullable: false),
                    default_criticality = table.Column<short>(type: "smallint", nullable: true),
                    expected_life_months = table.Column<int>(type: "integer", nullable: true),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    created_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_asset_categories", x => x.id);
                    table.CheckConstraint("ck_asset_categories_default_criticality_range", "default_criticality IS NULL OR default_criticality BETWEEN 0 AND 3");
                    table.CheckConstraint("ck_asset_categories_depth_non_negative", "depth >= 0");
                    table.CheckConstraint("ck_asset_categories_expected_life_positive", "expected_life_months IS NULL OR expected_life_months > 0");
                    table.CheckConstraint("ck_asset_categories_not_own_parent", "parent_category_id IS NULL OR parent_category_id <> id");
                    table.ForeignKey(
                        name: "fk_asset_categories_parent",
                        column: x => x.parent_category_id,
                        principalTable: "asset_categories",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "locations",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    site_id = table.Column<Guid>(type: "uuid", nullable: false),
                    parent_location_id = table.Column<Guid>(type: "uuid", nullable: true),
                    type = table.Column<short>(type: "smallint", nullable: false),
                    code = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    path = table.Column<string>(type: "character varying(600)", maxLength: 600, nullable: false),
                    depth = table.Column<int>(type: "integer", nullable: false),
                    gross_area_sqft = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    created_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_locations", x => x.id);
                    table.UniqueConstraint("ak_locations_id_site_id", x => new { x.id, x.site_id });
                    table.CheckConstraint("ck_locations_depth_non_negative", "depth >= 0");
                    table.CheckConstraint("ck_locations_gross_area_non_negative", "gross_area_sqft IS NULL OR gross_area_sqft >= 0");
                    table.CheckConstraint("ck_locations_not_own_parent", "parent_location_id IS NULL OR parent_location_id <> id");
                    table.CheckConstraint("ck_locations_type_range", "type BETWEEN 0 AND 4");
                    table.ForeignKey(
                        name: "fk_locations_parent_same_site",
                        columns: x => new { x.parent_location_id, x.site_id },
                        principalTable: "locations",
                        principalColumns: new[] { "id", "site_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_locations_site",
                        column: x => x.site_id,
                        principalTable: "sites",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "assets",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    asset_tag = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    description = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    category_id = table.Column<Guid>(type: "uuid", nullable: false),
                    site_id = table.Column<Guid>(type: "uuid", nullable: false),
                    location_id = table.Column<Guid>(type: "uuid", nullable: true),
                    parent_asset_id = table.Column<Guid>(type: "uuid", nullable: true),
                    status = table.Column<short>(type: "smallint", nullable: false),
                    criticality = table.Column<short>(type: "smallint", nullable: false),
                    manufacturer = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: true),
                    model = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: true),
                    serial_number = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: true),
                    barcode = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    purchase_date = table.Column<DateOnly>(type: "date", nullable: true),
                    purchase_cost = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    currency_code = table.Column<string>(type: "character(3)", fixedLength: true, maxLength: 3, nullable: true),
                    commissioned_on = table.Column<DateOnly>(type: "date", nullable: true),
                    warranty_expires_on = table.Column<DateOnly>(type: "date", nullable: true),
                    expected_life_months = table.Column<int>(type: "integer", nullable: true),
                    retired_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    retirement_reason = table.Column<string>(type: "character varying(400)", maxLength: 400, nullable: true),
                    disposed_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    notes = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    created_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_assets", x => x.id);
                    table.CheckConstraint("ck_assets_cost_has_currency", "purchase_cost IS NULL OR currency_code IS NOT NULL");
                    table.CheckConstraint("ck_assets_criticality_range", "criticality BETWEEN 0 AND 3");
                    table.CheckConstraint("ck_assets_disposed_has_date", "(status = 5) = (disposed_at_utc IS NOT NULL)");
                    table.CheckConstraint("ck_assets_expected_life_positive", "expected_life_months IS NULL OR expected_life_months > 0");
                    table.CheckConstraint("ck_assets_not_own_parent", "parent_asset_id IS NULL OR parent_asset_id <> id");
                    table.CheckConstraint("ck_assets_purchase_cost_non_negative", "purchase_cost IS NULL OR purchase_cost >= 0");
                    table.CheckConstraint("ck_assets_retired_has_date", "status NOT IN (4, 5) OR retired_at_utc IS NOT NULL");
                    table.CheckConstraint("ck_assets_status_range", "status BETWEEN 0 AND 5");
                    table.ForeignKey(
                        name: "fk_assets_category",
                        column: x => x.category_id,
                        principalTable: "asset_categories",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_assets_location_same_site",
                        columns: x => new { x.location_id, x.site_id },
                        principalTable: "locations",
                        principalColumns: new[] { "id", "site_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_assets_parent",
                        column: x => x.parent_asset_id,
                        principalTable: "assets",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_assets_site",
                        column: x => x.site_id,
                        principalTable: "sites",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "asset_documents",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    asset_id = table.Column<Guid>(type: "uuid", nullable: false),
                    document_type = table.Column<short>(type: "smallint", nullable: false),
                    title = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    file_name = table.Column<string>(type: "character varying(260)", maxLength: 260, nullable: false),
                    content_type = table.Column<string>(type: "character varying(127)", maxLength: 127, nullable: false),
                    size_bytes = table.Column<long>(type: "bigint", nullable: false),
                    storage_key = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: false),
                    valid_until = table.Column<DateOnly>(type: "date", nullable: true),
                    uploaded_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    uploaded_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_asset_documents", x => x.id);
                    table.CheckConstraint("ck_asset_documents_document_type_range", "document_type BETWEEN 0 AND 5");
                    table.CheckConstraint("ck_asset_documents_size_non_negative", "size_bytes >= 0");
                    table.ForeignKey(
                        name: "fk_asset_documents_asset",
                        column: x => x.asset_id,
                        principalTable: "assets",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_asset_documents_uploaded_by",
                        column: x => x.uploaded_by_user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "asset_lifecycle_events",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    asset_id = table.Column<Guid>(type: "uuid", nullable: false),
                    event_type = table.Column<short>(type: "smallint", nullable: false),
                    occurred_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    performed_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    actor_email = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    from_site_id = table.Column<Guid>(type: "uuid", nullable: true),
                    to_site_id = table.Column<Guid>(type: "uuid", nullable: true),
                    from_location_id = table.Column<Guid>(type: "uuid", nullable: true),
                    to_location_id = table.Column<Guid>(type: "uuid", nullable: true),
                    from_status = table.Column<short>(type: "smallint", nullable: true),
                    to_status = table.Column<short>(type: "smallint", nullable: true),
                    notes = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    details = table.Column<string>(type: "jsonb", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_asset_lifecycle_events", x => x.id);
                    table.CheckConstraint("ck_asset_lifecycle_events_event_type_range", "event_type BETWEEN 0 AND 8");
                    table.CheckConstraint("ck_asset_lifecycle_events_from_status_range", "from_status IS NULL OR from_status BETWEEN 0 AND 5");
                    table.CheckConstraint("ck_asset_lifecycle_events_to_status_range", "to_status IS NULL OR to_status BETWEEN 0 AND 5");
                    table.ForeignKey(
                        name: "fk_asset_lifecycle_events_asset",
                        column: x => x.asset_id,
                        principalTable: "assets",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_asset_lifecycle_events_from_location",
                        column: x => x.from_location_id,
                        principalTable: "locations",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_asset_lifecycle_events_from_site",
                        column: x => x.from_site_id,
                        principalTable: "sites",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_asset_lifecycle_events_performed_by",
                        column: x => x.performed_by_user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "fk_asset_lifecycle_events_to_location",
                        column: x => x.to_location_id,
                        principalTable: "locations",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_asset_lifecycle_events_to_site",
                        column: x => x.to_site_id,
                        principalTable: "sites",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "asset_meters",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    asset_id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    name = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    unit = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    meter_type = table.Column<short>(type: "smallint", nullable: false),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    created_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_asset_meters", x => x.id);
                    table.CheckConstraint("ck_asset_meters_meter_type_range", "meter_type BETWEEN 0 AND 1");
                    table.ForeignKey(
                        name: "fk_asset_meters_asset",
                        column: x => x.asset_id,
                        principalTable: "assets",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "meter_readings",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    meter_id = table.Column<Guid>(type: "uuid", nullable: false),
                    reading_value = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    read_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    source = table.Column<short>(type: "smallint", nullable: false),
                    recorded_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    notes = table.Column<string>(type: "character varying(400)", maxLength: 400, nullable: true),
                    created_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_meter_readings", x => x.id);
                    table.CheckConstraint("ck_meter_readings_source_range", "source BETWEEN 0 AND 2");
                    table.CheckConstraint("ck_meter_readings_value_non_negative", "reading_value >= 0");
                    table.ForeignKey(
                        name: "fk_meter_readings_meter",
                        column: x => x.meter_id,
                        principalTable: "asset_meters",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_meter_readings_recorded_by",
                        column: x => x.recorded_by_user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateIndex(
                name: "ix_asset_categories_code",
                table: "asset_categories",
                column: "code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_asset_categories_parent_category_id",
                table: "asset_categories",
                column: "parent_category_id");

            migrationBuilder.CreateIndex(
                name: "ix_asset_categories_path",
                table: "asset_categories",
                column: "path",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_asset_documents_asset_id",
                table: "asset_documents",
                column: "asset_id");

            migrationBuilder.CreateIndex(
                name: "ix_asset_documents_storage_key",
                table: "asset_documents",
                column: "storage_key",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_asset_documents_uploaded_by_user_id",
                table: "asset_documents",
                column: "uploaded_by_user_id");

            migrationBuilder.CreateIndex(
                name: "ix_asset_documents_valid_until",
                table: "asset_documents",
                column: "valid_until",
                filter: "valid_until IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_asset_lifecycle_events_asset_id_occurred_at_utc",
                table: "asset_lifecycle_events",
                columns: new[] { "asset_id", "occurred_at_utc" },
                descending: new[] { false, true });

            migrationBuilder.CreateIndex(
                name: "ix_asset_lifecycle_events_from_location_id",
                table: "asset_lifecycle_events",
                column: "from_location_id");

            migrationBuilder.CreateIndex(
                name: "ix_asset_lifecycle_events_from_site_id",
                table: "asset_lifecycle_events",
                column: "from_site_id");

            migrationBuilder.CreateIndex(
                name: "ix_asset_lifecycle_events_performed_by_user_id",
                table: "asset_lifecycle_events",
                column: "performed_by_user_id");

            migrationBuilder.CreateIndex(
                name: "ix_asset_lifecycle_events_to_location_id",
                table: "asset_lifecycle_events",
                column: "to_location_id");

            migrationBuilder.CreateIndex(
                name: "ix_asset_lifecycle_events_to_site_id",
                table: "asset_lifecycle_events",
                column: "to_site_id");

            migrationBuilder.CreateIndex(
                name: "ix_asset_meters_asset_id_code",
                table: "asset_meters",
                columns: new[] { "asset_id", "code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_assets_asset_tag",
                table: "assets",
                column: "asset_tag",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_assets_barcode",
                table: "assets",
                column: "barcode",
                unique: true,
                filter: "barcode IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_assets_category_id",
                table: "assets",
                column: "category_id");

            migrationBuilder.CreateIndex(
                name: "ix_assets_location_id",
                table: "assets",
                columns: new[] { "location_id", "site_id" });

            migrationBuilder.CreateIndex(
                name: "ix_assets_parent_asset_id",
                table: "assets",
                column: "parent_asset_id");

            migrationBuilder.CreateIndex(
                name: "ix_assets_serial_number",
                table: "assets",
                column: "serial_number");

            migrationBuilder.CreateIndex(
                name: "ix_assets_site_id_status",
                table: "assets",
                columns: new[] { "site_id", "status" });

            migrationBuilder.CreateIndex(
                name: "ix_locations_parent_location_id",
                table: "locations",
                columns: new[] { "parent_location_id", "site_id" });

            migrationBuilder.CreateIndex(
                name: "ix_locations_site_id_code",
                table: "locations",
                columns: new[] { "site_id", "code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_locations_site_id_path",
                table: "locations",
                columns: new[] { "site_id", "path" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_meter_readings_meter_id_read_at_utc",
                table: "meter_readings",
                columns: new[] { "meter_id", "read_at_utc" },
                unique: true,
                descending: new[] { false, true });

            migrationBuilder.CreateIndex(
                name: "ix_meter_readings_recorded_by_user_id",
                table: "meter_readings",
                column: "recorded_by_user_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "asset_documents");

            migrationBuilder.DropTable(
                name: "asset_lifecycle_events");

            migrationBuilder.DropTable(
                name: "meter_readings");

            migrationBuilder.DropTable(
                name: "asset_meters");

            migrationBuilder.DropTable(
                name: "assets");

            migrationBuilder.DropTable(
                name: "asset_categories");

            migrationBuilder.DropTable(
                name: "locations");
        }
    }
}
