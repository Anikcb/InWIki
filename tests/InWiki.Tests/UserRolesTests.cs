using InWiki.Core.Users;

namespace InWiki.Tests;

public class UserRolesTests
{
    [Theory]
    [InlineData(UserRole.Member, false)]
    [InlineData(UserRole.Editor, true)]
    [InlineData(UserRole.Admin, true)]
    public void Editors_and_admins_manage_documents(UserRole role, bool expected) =>
        Assert.Equal(expected, UserRoles.CanManageDocuments(role));

    [Theory]
    [InlineData(UserRole.Member, false)]
    [InlineData(UserRole.Editor, false)]
    [InlineData(UserRole.Admin, true)]
    public void Only_admins_manage_users(UserRole role, bool expected) =>
        Assert.Equal(expected, UserRoles.CanManageUsers(role));

    [Fact]
    public void Emails_are_compared_without_case_or_spaces() =>
        Assert.Equal("ceo@northwind.test", User.NormalizeEmail("  CEO@Northwind.Test "));
}
