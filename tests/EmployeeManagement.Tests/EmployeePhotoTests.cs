using System.Buffers.Binary;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using EmployeeManagement.Api.Data;
using EmployeeManagement.Models;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Formats.Jpeg;
using SixLabors.ImageSharp.Formats.Png;
using SixLabors.ImageSharp.PixelFormats;
using SixLabors.ImageSharp.Processing;

namespace EmployeeManagement.Tests;

public class PhotoTestApiFactory : WebApplicationFactory<Program>, IDisposable
{
    public string DbPath { get; } = Path.Combine(Path.GetTempPath(), $"emp_photo_db_{Guid.NewGuid():N}.db");
    public string TempWebRoot { get; } = Path.Combine(Path.GetTempPath(), $"emp_photo_webroot_{Guid.NewGuid():N}");

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        Directory.CreateDirectory(Path.Combine(TempWebRoot, "uploads", "employees"));
        builder.UseWebRoot(TempWebRoot);

        builder.ConfigureServices(services =>
        {
            var descriptor = services.SingleOrDefault(
                d => d.ServiceType == typeof(DbContextOptions<AppDbContext>));
            if (descriptor != null)
            {
                services.Remove(descriptor);
            }

            services.AddDbContext<AppDbContext>(options =>
                options.UseSqlite($"Data Source={DbPath}"));
        });
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        try
        {
            if (File.Exists(DbPath)) File.Delete(DbPath);
            if (Directory.Exists(TempWebRoot)) Directory.Delete(TempWebRoot, recursive: true);
        }
        catch
        {
            // Ignore temp cleanup locks
        }
    }
}

public class EmployeePhotoTests : IClassFixture<PhotoTestApiFactory>
{
    private readonly PhotoTestApiFactory _factory;
    private readonly HttpClient _client;
    private string? _authToken;

    public EmployeePhotoTests(PhotoTestApiFactory factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
    }

    private record LoginResult(string Token, string Role, string Username, string Message);

    private async Task EnsureAuthenticatedAsync()
    {
        if (_authToken != null)
        {
            return;
        }

        var loginResponse = await _client.PostAsJsonAsync("/api/auth/login", new
        {
            Username = "admin",
            Password = "Admin123!"
        });

        loginResponse.EnsureSuccessStatusCode();

        var loginResult = await loginResponse.Content.ReadFromJsonAsync<LoginResult>();
        _authToken = loginResult!.Token;

        _client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", _authToken);
    }

    private static byte[] CreateValidJpegBytes() => CreateImageBytes(ImageFormat.Jpeg);

    private static byte[] CreateValidPngBytes() => CreateImageBytes(ImageFormat.Png);

    /// <summary>
    /// Smallest valid lossless WebP payload (1x1 pixel).
    /// </summary>
    private static byte[] CreateValidWebPBytes() =>
        Convert.FromBase64String("UklGRiQAAABXRUJQVlA4IBgAAAAwAQCdASoBAAEAAUAmJaQAA3AA/v89WAAAAA==");

    private static byte[] CreateLargePngBytes(int width, int height)
    {
        using var image = new Image<Rgba32>(width, height);
        image.Mutate(context => context.BackgroundColor(Color.SteelBlue));

        using var stream = new MemoryStream();
        image.Save(stream, new PngEncoder());
        return stream.ToArray();
    }

    private static byte[] CreateImageBytes(ImageFormat format)
    {
        using var image = new Image<Rgba32>(120, 90);
        image.Mutate(context => context.BackgroundColor(Color.SteelBlue));

        using var stream = new MemoryStream();
        if (format == ImageFormat.Png)
        {
            image.Save(stream, new PngEncoder());
        }
        else
        {
            image.Save(stream, new JpegEncoder { Quality = 80 });
        }

        return stream.ToArray();
    }

    private enum ImageFormat
    {
        Jpeg,
        Png
    }

    private static MultipartFormDataContent BuildFileContent(byte[] bytes, string fileName, string contentType)
    {
        var form = new MultipartFormDataContent();
        var payload = new ByteArrayContent(bytes);
        payload.Headers.ContentType = MediaTypeHeaderValue.Parse(contentType);
        form.Add(payload, "file", fileName);
        return form;
    }

    private string MapRelativePathToDisk(string relativePhotoPath)
    {
        var trimmed = relativePhotoPath.TrimStart('/').Replace('/', Path.DirectorySeparatorChar);
        return Path.Combine(_factory.TempWebRoot, trimmed);
    }

    /// <summary>
    /// Creates an extra employee because the seed only provides four records.
    /// </summary>
    private async Task<int> CreateEmployeeAsync(string firstName, string email)
    {
        var departments = await _client.GetFromJsonAsync<Department[]>("/api/departments");
        var departmentId = departments!.First().DepartmentId;

        var response = await _client.PostAsJsonAsync("/api/employees", new
        {
            FirstName = firstName,
            LastName = "Photo",
            Email = email,
            DateOfBirth = "1990-05-05",
            Gender = 1,
            DepartmentId = departmentId
        });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var created = await response.Content.ReadFromJsonAsync<Employee>();
        Assert.NotNull(created);
        return created!.EmployeeId;
    }

    [Fact]
    public async Task UploadPhoto_JpgPngWebP_SucceedsAndGeneratesUniqueNames()
    {
        await EnsureAuthenticatedAsync();

        // JPG
        using (var jpgForm = BuildFileContent(CreateValidJpegBytes(), "my-unsafe-name.jpg", "image/jpeg"))
        {
            var resp = await _client.PostAsync("/api/employees/1/photo", jpgForm);
            Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
            var emp = await resp.Content.ReadFromJsonAsync<Employee>();
            Assert.NotNull(emp);
            Assert.StartsWith("/uploads/employees/", emp!.PhotoPath);
            Assert.EndsWith(".jpg", emp.PhotoPath);
            Assert.DoesNotContain("my-unsafe-name", emp.PhotoPath);
            Assert.True(File.Exists(MapRelativePathToDisk(emp.PhotoPath)));

            // A thumbnail is generated next to the full-size image.
            Assert.NotNull(emp.PhotoThumbnailPath);
            Assert.EndsWith("_thumb.png", emp.PhotoThumbnailPath);
            Assert.True(File.Exists(MapRelativePathToDisk(emp.PhotoThumbnailPath)));

            var staticGet = await _client.GetAsync(emp.PhotoPath);
            Assert.Equal(HttpStatusCode.OK, staticGet.StatusCode);

            var thumbnailGet = await _client.GetAsync(emp.PhotoThumbnailPath!);
            Assert.Equal(HttpStatusCode.OK, thumbnailGet.StatusCode);
        }

        // PNG
        using (var pngForm = BuildFileContent(CreateValidPngBytes(), "avatar.png", "image/png"))
        {
            var resp = await _client.PostAsync("/api/employees/2/photo", pngForm);
            Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
            var emp = await resp.Content.ReadFromJsonAsync<Employee>();
            Assert.NotNull(emp);
            Assert.EndsWith(".png", emp!.PhotoPath);
            Assert.True(File.Exists(MapRelativePathToDisk(emp.PhotoPath)));
        }

        // WebP (normalized to JPEG on disk)
        using (var webpForm = BuildFileContent(CreateValidWebPBytes(), "avatar.webp", "image/webp"))
        {
            var resp = await _client.PostAsync("/api/employees/3/photo", webpForm);
            Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
            var emp = await resp.Content.ReadFromJsonAsync<Employee>();
            Assert.NotNull(emp);
            Assert.EndsWith(".jpg", emp!.PhotoPath);
            Assert.True(File.Exists(MapRelativePathToDisk(emp.PhotoPath)));
        }
    }

    [Fact]
    public async Task UploadPhoto_RejectsOversizedForbiddenAndDisguisedExecutableFiles()
    {
        await EnsureAuthenticatedAsync();

        // > 2 MB
        var oversized = new byte[(2 * 1024 * 1024) + 128];
        CreateValidJpegBytes().CopyTo(oversized, 0);
        using (var oversizedForm = BuildFileContent(oversized, "huge.jpg", "image/jpeg"))
        {
            var resp = await _client.PostAsync("/api/employees/1/photo", oversizedForm);
            Assert.Equal(HttpStatusCode.BadRequest, resp.StatusCode);
        }

        // Disallowed extension (.exe / .svg)
        using (var svgForm = BuildFileContent("<svg></svg>"u8.ToArray(), "icon.svg", "image/svg+xml"))
        {
            var resp = await _client.PostAsync("/api/employees/1/photo", svgForm);
            Assert.Equal(HttpStatusCode.BadRequest, resp.StatusCode);
        }

        // Disguised PE executable (MZ header) renamed to .png
        var disguisedExe = new byte[] { (byte)'M', (byte)'Z', 0x90, 0x00, 0x03, 0x00, 0x00, 0x00, 0x04, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00 };
        using (var exeForm = BuildFileContent(disguisedExe, "malware.png", "image/png"))
        {
            var resp = await _client.PostAsync("/api/employees/1/photo", exeForm);
            Assert.Equal(HttpStatusCode.BadRequest, resp.StatusCode);
        }

        // Corrupted bytes with .jpg extension
        var corrupted = "not-a-jpeg-file-at-all"u8.ToArray();
        using (var corruptForm = BuildFileContent(corrupted, "broken.jpg", "image/jpeg"))
        {
            var resp = await _client.PostAsync("/api/employees/1/photo", corruptForm);
            Assert.Equal(HttpStatusCode.BadRequest, resp.StatusCode);
        }

        // Mismatched magic bytes (PNG bytes uploaded with .jpg extension)
        using (var mismatchForm = BuildFileContent(CreateValidPngBytes(), "mismatch.jpg", "image/jpeg"))
        {
            var resp = await _client.PostAsync("/api/employees/1/photo", mismatchForm);
            Assert.Equal(HttpStatusCode.BadRequest, resp.StatusCode);
        }
    }

    [Fact]
    public async Task UploadAndDeletePhoto_NonExistentEmployee_ReturnsNotFound()
    {
        await EnsureAuthenticatedAsync();

        using var form = BuildFileContent(CreateValidPngBytes(), "photo.png", "image/png");
        var uploadResp = await _client.PostAsync("/api/employees/99999/photo", form);
        Assert.Equal(HttpStatusCode.NotFound, uploadResp.StatusCode);

        var deleteResp = await _client.DeleteAsync("/api/employees/99999/photo");
        Assert.Equal(HttpStatusCode.NotFound, deleteResp.StatusCode);
    }

    [Fact]
    public async Task ReplaceAndDeletePhoto_CleansOldFilePreservesOthersAndPersistsInSqlite()
    {
        await EnsureAuthenticatedAsync();

        // Upload first photo for employee 4
        string firstPhotoPath;
        string firstThumbnailPath;
        using (var form1 = BuildFileContent(CreateValidJpegBytes(), "first.jpg", "image/jpeg"))
        {
            var resp1 = await _client.PostAsync("/api/employees/4/photo", form1);
            Assert.Equal(HttpStatusCode.OK, resp1.StatusCode);
            var uploaded = (await resp1.Content.ReadFromJsonAsync<Employee>())!;
            firstPhotoPath = uploaded.PhotoPath;
            firstThumbnailPath = uploaded.PhotoThumbnailPath!;
        }
        var firstDiskPath = MapRelativePathToDisk(firstPhotoPath);
        Assert.True(File.Exists(firstDiskPath));
        Assert.True(File.Exists(MapRelativePathToDisk(firstThumbnailPath)));

        // Upload replacement photo for employee 4 -> old file deleted, new file saved
        string secondPhotoPath;
        string secondThumbnailPath;
        using (var form2 = BuildFileContent(CreateValidPngBytes(), "second.png", "image/png"))
        {
            var resp2 = await _client.PostAsync("/api/employees/4/photo", form2);
            Assert.Equal(HttpStatusCode.OK, resp2.StatusCode);
            var uploaded = (await resp2.Content.ReadFromJsonAsync<Employee>())!;
            secondPhotoPath = uploaded.PhotoPath;
            secondThumbnailPath = uploaded.PhotoThumbnailPath!;
        }
        var secondDiskPath = MapRelativePathToDisk(secondPhotoPath);
        Assert.NotEqual(firstPhotoPath, secondPhotoPath);
        Assert.False(File.Exists(firstDiskPath));
        Assert.False(File.Exists(MapRelativePathToDisk(firstThumbnailPath)));
        Assert.True(File.Exists(secondDiskPath));
        Assert.True(File.Exists(MapRelativePathToDisk(secondThumbnailPath)));

        // Verify persistence directly in a fresh AppDbContext reading the same SQLite file
        var dbOptions = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite($"Data Source={_factory.DbPath}")
            .Options;
        using (var verifyDb = new AppDbContext(dbOptions))
        {
            var persisted = await verifyDb.Employees.AsNoTracking().FirstAsync(e => e.EmployeeId == 4);
            Assert.Equal(secondPhotoPath, persisted.PhotoPath);
            Assert.Equal(secondThumbnailPath, persisted.PhotoThumbnailPath);
        }

        // Delete photo -> reverts to default avatar and removes second file from disk
        var deleteResp = await _client.DeleteAsync("/api/employees/4/photo");
        Assert.Equal(HttpStatusCode.OK, deleteResp.StatusCode);
        var afterDelete = await deleteResp.Content.ReadFromJsonAsync<Employee>();
        Assert.Equal("images/avatar-default.svg", afterDelete!.PhotoPath);
        Assert.Null(afterDelete.PhotoThumbnailPath);
        Assert.False(File.Exists(secondDiskPath));
        Assert.False(File.Exists(MapRelativePathToDisk(secondThumbnailPath)));
    }

    [Fact]
    public async Task UploadPhoto_LargeImage_IsResizedAndThumbnailGenerated()
    {
        await EnsureAuthenticatedAsync();

        var employeeId = await CreateEmployeeAsync("Large", "large.photo@example.com");

        using (var form = BuildFileContent(CreateLargePngBytes(1200, 900), "large.png", "image/png"))
        {
            var resp = await _client.PostAsync($"/api/employees/{employeeId}/photo", form);
            Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
            var emp = await resp.Content.ReadFromJsonAsync<Employee>();
            Assert.NotNull(emp);
            Assert.NotNull(emp!.PhotoThumbnailPath);

            using var stored = Image.Load(MapRelativePathToDisk(emp.PhotoPath));
            Assert.True(stored.Width <= 512, $"Expected a width of 512 or less, got {stored.Width}.");
            Assert.True(stored.Height <= 512, $"Expected a height of 512 or less, got {stored.Height}.");

            using var thumbnail = Image.Load(MapRelativePathToDisk(emp.PhotoThumbnailPath!));
            Assert.True(thumbnail.Width <= 128, $"Expected a thumbnail width of 128 or less, got {thumbnail.Width}.");
            Assert.True(thumbnail.Height <= 128, $"Expected a thumbnail height of 128 or less, got {thumbnail.Height}.");
        }
    }

    [Fact]
    public async Task SoftDelete_KeepsPhotoFiles_AndPurgeRemovesThem()
    {
        await EnsureAuthenticatedAsync();

        var employeeId = await CreateEmployeeAsync("Trashed", "trashed.photo@example.com");

        string photoPath;
        string thumbnailPath;
        using (var form = BuildFileContent(CreateValidPngBytes(), "trash-photo.png", "image/png"))
        {
            var resp = await _client.PostAsync($"/api/employees/{employeeId}/photo", form);
            Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
            var emp = await resp.Content.ReadFromJsonAsync<Employee>();
            photoPath = emp!.PhotoPath;
            thumbnailPath = emp.PhotoThumbnailPath!;
        }

        // Moving to the trash keeps the files so the record can be restored.
        var deleteResp = await _client.DeleteAsync($"/api/employees/{employeeId}");
        Assert.Equal(HttpStatusCode.OK, deleteResp.StatusCode);
        Assert.True(File.Exists(MapRelativePathToDisk(photoPath)));
        Assert.True(File.Exists(MapRelativePathToDisk(thumbnailPath)));

        // Purging removes the files for good.
        var purgeResp = await _client.DeleteAsync($"/api/employees/{employeeId}/purge");
        Assert.Equal(HttpStatusCode.OK, purgeResp.StatusCode);
        Assert.False(File.Exists(MapRelativePathToDisk(photoPath)));
        Assert.False(File.Exists(MapRelativePathToDisk(thumbnailPath)));
    }

    [Fact]
    public async Task CleanupOrphanedPhotos_RemovesUnreferencedFilesAndKeepsReferencedOnes()
    {
        await EnsureAuthenticatedAsync();

        var employeeId = await CreateEmployeeAsync("Keeper", "keeper.photo@example.com");

        string referencedPath;
        using (var form = BuildFileContent(CreateValidPngBytes(), "kept.png", "image/png"))
        {
            var resp = await _client.PostAsync($"/api/employees/{employeeId}/photo", form);
            Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
            referencedPath = (await resp.Content.ReadFromJsonAsync<Employee>())!.PhotoPath;
        }

        // Simulate an orphan left behind by a previous failed upload.
        var orphanPath = Path.Combine(_factory.TempWebRoot, "uploads", "employees", "orphan-file.png");
        await File.WriteAllBytesAsync(orphanPath, CreateValidPngBytes());
        Assert.True(File.Exists(orphanPath));

        var cleanupResp = await _client.PostAsync("/api/employees/photos/cleanup-orphans", null);
        Assert.Equal(HttpStatusCode.OK, cleanupResp.StatusCode);

        Assert.False(File.Exists(orphanPath));
        Assert.True(File.Exists(MapRelativePathToDisk(referencedPath)));
    }

    [Fact]
    public async Task CleanupOrphanedPhotos_DoesNotDeleteNonPhotoFiles()
    {
        await EnsureAuthenticatedAsync();

        var uploadsRoot = Path.Combine(_factory.TempWebRoot, "uploads", "employees");

        // A placeholder kept in version control, a macOS metadata file and a
        // health-check probe: none of them is a managed photo.
        var placeholderPath = Path.Combine(uploadsRoot, ".gitkeep");
        var metadataPath = Path.Combine(uploadsRoot, ".DS_Store");
        var probePath = Path.Combine(uploadsRoot, ".healthcheck-1234.tmp");

        await File.WriteAllTextAsync(placeholderPath, string.Empty);
        await File.WriteAllTextAsync(metadataPath, string.Empty);
        await File.WriteAllTextAsync(probePath, "ok");

        var cleanupResp = await _client.PostAsync("/api/employees/photos/cleanup-orphans", null);
        Assert.Equal(HttpStatusCode.OK, cleanupResp.StatusCode);

        Assert.True(File.Exists(placeholderPath));
        Assert.True(File.Exists(metadataPath));
        Assert.True(File.Exists(probePath));
    }

    [Fact]
    public async Task ReplacePhoto_DoesNotDeleteFileWhenReferencedByAnotherEmployee()
    {
        await EnsureAuthenticatedAsync();

        // Upload photo for employee 2
        string sharedPath;
        using (var form = BuildFileContent(CreateValidPngBytes(), "shared.png", "image/png"))
        {
            var resp = await _client.PostAsync("/api/employees/2/photo", form);
            Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
            sharedPath = (await resp.Content.ReadFromJsonAsync<Employee>())!.PhotoPath;
        }

        // Assign same PhotoPath to employee 3 in DB to simulate shared reference
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var emp3 = await db.Employees.FirstAsync(e => e.EmployeeId == 3);
            emp3.PhotoPath = sharedPath;
            await db.SaveChangesAsync();
        }

        // Delete photo on employee 2 -> shared file MUST NOT be deleted because employee 3 still uses it
        var deleteResp = await _client.DeleteAsync("/api/employees/2/photo");
        Assert.Equal(HttpStatusCode.OK, deleteResp.StatusCode);
        Assert.True(File.Exists(MapRelativePathToDisk(sharedPath)));
    }
}

