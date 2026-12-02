using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DemoMVC.Migrations.Identity
{
    /// <inheritdoc />
    public partial class AddRoleActionPermissions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "RoleActionPermissions",
                columns: table => new
                {
                    RoleId = table.Column<string>(type: "TEXT", nullable: false),
                    ActionKey = table.Column<string>(type: "TEXT", maxLength: 256, nullable: false),
                    ControllerName = table.Column<string>(type: "TEXT", maxLength: 128, nullable: false),
                    ActionName = table.Column<string>(type: "TEXT", maxLength: 128, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RoleActionPermissions", x => new { x.RoleId, x.ActionKey });
                    table.ForeignKey(
                        name: "FK_RoleActionPermissions_AspNetRoles_RoleId",
                        column: x => x.RoleId,
                        principalTable: "AspNetRoles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "RoleActionPermissions");
        }
    }
}
