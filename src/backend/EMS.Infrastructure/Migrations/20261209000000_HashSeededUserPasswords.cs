using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EMS.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class HashSeededUserPasswords : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.UpdateData(
                table: "Users",
                keyColumn: "Id",
                keyValue: new Guid("00000000-0000-0000-0000-000000000003"),
                column: "PasswordHash",
                value: "PBKDF2$SHA256$100000$RU1TX0FkbWluX1NhbHQwMQ==$H5cJGi+HUir1BJGN7aC1bPaNXygDeLl5M1q/7dJRDMo=");

            migrationBuilder.UpdateData(
                table: "Users",
                keyColumn: "Id",
                keyValue: new Guid("00000000-0000-0000-0000-000000000004"),
                column: "PasswordHash",
                value: "PBKDF2$SHA256$100000$RU1TX1VzZXIxX1NhbHQwMg==$aIJVVzgZt10TwlaQgg7NgYoRUiS2e3eCKazbIkmOUoE=");

            migrationBuilder.UpdateData(
                table: "Users",
                keyColumn: "Id",
                keyValue: new Guid("00000000-0000-0000-0000-000000000005"),
                column: "PasswordHash",
                value: "PBKDF2$SHA256$100000$RU1TX1VzZXIyX1NhbHQwMw==$cAPp8bXgGHTE8hMqBqd9GiRqI7wYguY52kx+VvV6zWQ=");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.UpdateData(
                table: "Users",
                keyColumn: "Id",
                keyValue: new Guid("00000000-0000-0000-0000-000000000003"),
                column: "PasswordHash",
                value: "Admin123!");

            migrationBuilder.UpdateData(
                table: "Users",
                keyColumn: "Id",
                keyValue: new Guid("00000000-0000-0000-0000-000000000004"),
                column: "PasswordHash",
                value: "User123!");

            migrationBuilder.UpdateData(
                table: "Users",
                keyColumn: "Id",
                keyValue: new Guid("00000000-0000-0000-0000-000000000005"),
                column: "PasswordHash",
                value: "User123!");
        }
    }
}
