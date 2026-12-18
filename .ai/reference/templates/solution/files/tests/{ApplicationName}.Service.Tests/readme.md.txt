# AspireWorkspace.Service.Tests

Integration tests for `AspireWorkspace.Service.Api`. `CustomWebApplicationFactory` boots the real host in
process and replaces the database with the EF Core in-memory provider, so no server is needed. Each test
creates its own factory and therefore its own store. Run with
`dotnet test tests/AspireWorkspace.Service.Tests`.
