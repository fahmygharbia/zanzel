using Zanzel.Core.Models;
using Zanzel.Core.Services;

namespace Zanzel.Tests;

public class CategoryTests
{
    [Theory]
    [InlineData("movie.mp4", FileCategory.video)]
    [InlineData("clip.MKV", FileCategory.video)]
    [InlineData("song.mp3", FileCategory.audio)]
    [InlineData("podcast.m4a", FileCategory.audio)]
    [InlineData("photo.jpg", FileCategory.image)]
    [InlineData("logo.PNG", FileCategory.image)]
    [InlineData("report.pdf", FileCategory.document)]
    [InlineData("sheet.xlsx", FileCategory.document)]
    [InlineData("setup.exe", FileCategory.application)]
    [InlineData("bundle.zip", FileCategory.application)]
    [InlineData("mystery.bin", FileCategory.other)]
    [InlineData("noextension", FileCategory.other)]
    public void FileNamesLandInTheRightCategory(string name, FileCategory expected)
    {
        Assert.Equal(expected, Categories.FromFileName(name));
    }

    [Theory]
    [InlineData("image/png", FileCategory.image)]
    [InlineData("image/jpeg; charset=binary", FileCategory.image)]
    [InlineData("application/pdf", FileCategory.document)]
    [InlineData("text/plain", FileCategory.document)]
    [InlineData("video/mp4", FileCategory.video)]
    [InlineData("audio/mpeg", FileCategory.audio)]
    [InlineData("application/zip", FileCategory.application)]
    [InlineData("application/octet-stream", FileCategory.other)]
    [InlineData("", FileCategory.other)]
    public void ContentTypesLandInTheRightCategory(string type, FileCategory expected)
    {
        Assert.Equal(expected, Categories.FromContentType(type));
    }

    [Theory]
    [InlineData("https://x.com/photo.jpg", true)]
    [InlineData("https://x.com/file.pdf?token=1", true)]
    [InlineData("https://x.com/watch?v=abc", false)]
    [InlineData("https://x.com/page", false)]
    [InlineData("https://x.com/", false)]
    public void RecognisesLinksThatPointAtAFile(string url, bool expected)
    {
        Assert.Equal(expected, Categories.LooksLikeDirectFile(url));
    }

    [Fact]
    public void EveryCategoryHasAFolderName()
    {
        foreach (var category in Categories.All)
            Assert.False(string.IsNullOrWhiteSpace(Categories.FolderName(category)));
    }

    [Fact]
    public void CategoriesGetASubfolderOfTheProjectFolder()
    {
        var settings = new AppSettingsModel { ProjectFolder = @"C:\Downloads\Zanzel" };
        settings.Normalize();

        Assert.Equal(Path.Combine(@"C:\Downloads\Zanzel", "Images"), settings.FolderFor(FileCategory.image));
        Assert.Equal(Path.Combine(@"C:\Downloads\Zanzel", "Documents"), settings.FolderFor(FileCategory.document));
        Assert.Equal(Path.Combine(@"C:\Downloads\Zanzel", "Video"), settings.FolderFor(FileCategory.video));
    }

    [Fact]
    public void AnAssignedFolderWins()
    {
        var settings = new AppSettingsModel
        {
            ProjectFolder = "/tmp/project",
            CategoryFolders = new Dictionary<string, string> { ["image"] = "/tmp/pictures" }
        };
        settings.Normalize();

        Assert.Equal("/tmp/pictures", settings.FolderFor(FileCategory.image));
        Assert.Equal(Path.Combine("/tmp/project", "Audio"), settings.FolderFor(FileCategory.audio));
    }

    [Fact]
    public void OldSettingsMigrateToTheProjectFolder()
    {
        var model = new AppSettingsModel();
        model.ApplyDto(new SettingsDto { DownloadFolder = "/tmp/old" });
        model.Normalize();
        Assert.Equal("/tmp/old", model.ProjectFolder);
        Assert.Equal(Path.Combine("/tmp/old", "Images"), model.FolderFor(FileCategory.image));
    }

    [Fact]
    public void ThemeFallsBackToAuto()
    {
        var settings = new AppSettingsModel { Theme = "purple" };
        settings.Normalize();
        Assert.Equal("auto", settings.Theme);
    }

    [Fact]
    public void AFileRequestBecomesAFileJobWithACategory()
    {
        var job = Assert.Single(new JobService().Create(new CreateJobsRequest
        {
            Url = "https://x.com/photo.jpg",
            Kind = "file",
            Title = "photo.jpg",
            ContentType = "image/jpeg"
        }));

        Assert.Equal(JobKind.file, job.Kind);
        Assert.Equal(FileCategory.image, job.Category);
        Assert.Equal("image/jpeg", job.ContentType);
    }

    [Fact]
    public void AMediaRequestKeepsItsMediaCategory()
    {
        var audio = Assert.Single(new JobService().Create(new CreateJobsRequest { Url = "https://x.com/v", Kind = "audio" }));
        Assert.Equal(FileCategory.audio, audio.Category);

        var video = Assert.Single(new JobService().Create(new CreateJobsRequest { Url = "https://x.com/v", Kind = "video" }));
        Assert.Equal(FileCategory.video, video.Category);
    }
}
