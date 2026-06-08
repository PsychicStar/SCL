namespace SCL.Core.Models;

// ===== CurseForge API DTOs =====

public class CurseForgeSearchResult
{
    public List<CurseForgeProject> Data { get; set; } = [];
    public CurseForgePagination? Pagination { get; set; }
}

public class CurseForgePagination
{
    public int Index { get; set; }
    public int PageSize { get; set; }
    public int ResultCount { get; set; }
    public int TotalCount { get; set; }
}

public class CurseForgeProjectResponse
{
    public CurseForgeProject? Data { get; set; }
}

public class CurseForgeFilesResponse
{
    public List<CurseForgeFile> Data { get; set; } = [];
}

public class CurseForgeProject
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Summary { get; set; } = string.Empty;
    public long DownloadCount { get; set; }
    public string DateModified { get; set; } = string.Empty;
    public string DateReleased { get; set; } = string.Empty;
    public CurseForgeProjectLogo? Logo { get; set; }
    public List<CurseForgeCategory> Categories { get; set; } = [];
    public List<CurseForgeAuthor>? Authors { get; set; }

    public string IconUrl => Logo?.ThumbnailUrl ?? "";
    public string Author => Authors?.FirstOrDefault()?.Name ?? "Unknown";
}

public class CurseForgeProjectLogo
{
    public int Id { get; set; }
    public string ThumbnailUrl { get; set; } = string.Empty;
    public string Url { get; set; } = string.Empty;
}

public class CurseForgeCategory
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
}

public class CurseForgeAuthor
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
}

public class CurseForgeFile
{
    public int Id { get; set; }
    public string FileName { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public string DownloadUrl { get; set; } = string.Empty;
    public long FileLength { get; set; }
    public string FileDate { get; set; } = string.Empty;
    public int ReleaseType { get; set; } // 1=Release, 2=Beta, 3=Alpha
}
