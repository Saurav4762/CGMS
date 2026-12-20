namespace CGMS.Infrastructure.Persistence.Configurations;

internal static class SuperAdminAccountMigration
{
    internal const string MoveToSeparateTable = """
        INSERT INTO "SuperAdminAccounts" ("Id", "Email", "NormalizedEmail", "DisplayName", "PasswordHash", "IsActive")
        SELECT u."Id", u."Email", COALESCE(u."NormalizedEmail", upper(u."Email")), u."DisplayName", u."PasswordHash", u."IsActive"
        FROM "Users" u
        WHERE EXISTS (
            SELECT 1 FROM "UserRoles" grant_row
            JOIN "Roles" role ON role."Id" = grant_row."RoleId"
            WHERE grant_row."UserId" = u."Id" AND role."Name" = 'SuperAdmin'
        );

        DELETE FROM "UserRoles" grant_row
        USING "Roles" role, "SuperAdminAccounts" account
        WHERE grant_row."RoleId" = role."Id" AND role."Name" = 'SuperAdmin'
          AND grant_row."UserId" = account."Id";

        DELETE FROM "Users" u
        USING "SuperAdminAccounts" account
        WHERE u."Id" = account."Id";
        """;

    internal const string RestoreCollegeTable = """
        INSERT INTO "Users" ("Id", "Email", "NormalizedEmail", "DisplayName", "PasswordHash", "IsActive")
        SELECT "Id", "Email", "NormalizedEmail", "DisplayName", "PasswordHash", "IsActive"
        FROM "SuperAdminAccounts";

        INSERT INTO "Roles" ("Id", "Name")
        SELECT gen_random_uuid(), 'SuperAdmin'
        WHERE EXISTS (SELECT 1 FROM "SuperAdminAccounts")
        ON CONFLICT ("Name") DO NOTHING;

        INSERT INTO "UserRoles" ("Id", "UserId", "RoleId")
        SELECT gen_random_uuid(), account."Id", role."Id"
        FROM "SuperAdminAccounts" account CROSS JOIN "Roles" role
        WHERE role."Name" = 'SuperAdmin';
        """;
}
