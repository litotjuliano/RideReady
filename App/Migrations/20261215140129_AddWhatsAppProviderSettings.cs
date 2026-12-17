using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RideReady.Migrations
{
    /// <inheritdoc />
    public partial class AddWhatsAppProviderSettings : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "WhatsAppProviderSettings",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false),
                    ActiveProvider = table.Column<string>(type: "text", nullable: false),
                    ApiUrl = table.Column<string>(type: "text", nullable: false),
                    PhoneNumberId = table.Column<string>(type: "text", nullable: false),
                    BusinessAccountId = table.Column<string>(type: "text", nullable: false),
                    AccessTokenProtected = table.Column<string>(type: "text", nullable: false),
                    TemplateName = table.Column<string>(type: "text", nullable: false),
                    TemplateLanguage = table.Column<string>(type: "text", nullable: false),
                    DriverDetailsTemplateName = table.Column<string>(type: "text", nullable: false),
                    TwilioAccountSid = table.Column<string>(type: "text", nullable: false),
                    TwilioAuthTokenProtected = table.Column<string>(type: "text", nullable: false),
                    TwilioFromNumber = table.Column<string>(type: "text", nullable: false),
                    TwilioTemplateContentSid = table.Column<string>(type: "text", nullable: false),
                    TwilioDriverDetailsContentSid = table.Column<string>(type: "text", nullable: false),
                    OperatorPhone = table.Column<string>(type: "text", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WhatsAppProviderSettings", x => x.Id);
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "WhatsAppProviderSettings");
        }
    }
}
