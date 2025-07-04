using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RetailCore_Securities_Management.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class addedBulktrackingToSecurityBooking : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "BulkUploadId",
                table: "SecurityBookingRequests",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "BulkUploadSequence",
                table: "SecurityBookingRequests",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "BulkUploadTotalCount",
                table: "SecurityBookingRequests",
                type: "integer",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "BulkUploadId",
                table: "SecurityBookingRequests");

            migrationBuilder.DropColumn(
                name: "BulkUploadSequence",
                table: "SecurityBookingRequests");

            migrationBuilder.DropColumn(
                name: "BulkUploadTotalCount",
                table: "SecurityBookingRequests");
        }
    }
}
