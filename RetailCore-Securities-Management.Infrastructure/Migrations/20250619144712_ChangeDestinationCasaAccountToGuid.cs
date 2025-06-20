using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RetailCore_Securities_Management.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class ChangeDestinationCasaAccountToGuid : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Commsission",
                table: "ProductRequests");

            migrationBuilder.DropColumn(
                name: "SecAndFmdqCharge",
                table: "ProductRequests");

            migrationBuilder.Sql(@"
                ALTER TABLE ""Products"" 
                ALTER COLUMN ""SecAndFmdqCharge"" TYPE uuid 
                USING ""SecAndFmdqCharge""::uuid;

                UPDATE ""Products"" 
                SET ""SecAndFmdqCharge"" = '00000000-0000-0000-0000-000000000000' 
                WHERE ""SecAndFmdqCharge"" IS NULL;

                ALTER TABLE ""Products"" 
                ALTER COLUMN ""SecAndFmdqCharge"" SET NOT NULL;

                ALTER TABLE ""Products"" 
                ALTER COLUMN ""SecAndFmdqCharge"" SET DEFAULT '00000000-0000-0000-0000-000000000000';
                ");

            migrationBuilder.Sql(@"
                ALTER TABLE ""Products"" 
                ALTER COLUMN ""Commsission"" TYPE uuid 
                USING ""Commsission""::uuid;

                UPDATE ""Products"" 
                SET ""Commsission"" = '00000000-0000-0000-0000-000000000000' 
                WHERE ""Commsission"" IS NULL;

                ALTER TABLE ""Products"" 
                ALTER COLUMN ""Commsission"" SET NOT NULL;

                ALTER TABLE ""Products"" 
                ALTER COLUMN ""Commsission"" SET DEFAULT '00000000-0000-0000-0000-000000000000';
                ");

        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<string>(
                name: "SecAndFmdqCharge",
                table: "Products",
                type: "text",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uuid");

            migrationBuilder.AlterColumn<string>(
                name: "Commsission",
                table: "Products",
                type: "text",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uuid");

            migrationBuilder.AddColumn<string>(
                name: "Commsission",
                table: "ProductRequests",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SecAndFmdqCharge",
                table: "ProductRequests",
                type: "text",
                nullable: true);
        }
    }
}
