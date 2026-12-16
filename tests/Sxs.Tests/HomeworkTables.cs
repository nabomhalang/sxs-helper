using Sxs.Core.Homework;

namespace Sxs.Tests;

/// <summary>시험에만 쓰는 숙제 표: 실제 표에서 「시험 중」(trial)만 바꾼 것 (실제 표 · 앱은 그대로).</summary>
internal static class HomeworkTables
{
    /// <summary>결투장만 고를 수 있는 표: 시험 중인 흐름이 다 「확인 전」 인 것처럼.</summary>
    public static readonly HomeworkTable Locked = With("trial = false");

    /// <summary>흐름이 다 「확인함」 인 표.</summary>
    public static readonly HomeworkTable AllVerified = With("verified = true");

    private static HomeworkTable With(string trial)
    {
        string dir = Directory.CreateTempSubdirectory("sxs-hwt-").FullName;
        try
        {
            string text = File.ReadAllText(Path.Combine(Paint.DataDir, HomeworkTable.FileName));
            File.WriteAllText(Path.Combine(dir, HomeworkTable.FileName), text.Replace("trial = true", trial, StringComparison.Ordinal));
            return HomeworkTable.Load(dir);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }
}
