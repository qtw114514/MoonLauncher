using System.Collections.Generic;

namespace MoonLauncher.Abstractions.Game
{
    // 崩溃分析结果的数据契约；放在 Abstractions 是因为 IDialogService 的参数不能引用 Core（依赖方向）
    public enum CrashCauseKind
    {
        JavaVersion,
        Memory,
        MissingDependency,
        ModConflict,
        GraphicsDriver,
        Unknown,
    }

    public sealed class CrashCause
    {
        public CrashCauseKind Kind { get; set; }

        public string Message { get; set; }

        public string Details { get; set; }
    }

    public sealed class CrashReport
    {
        public string Title { get; set; }

        public string SourceLogName { get; set; }

        public string LogText { get; set; }

        public List<CrashCause> Causes { get; } = new List<CrashCause>();

        public List<string> Suggestions { get; } = new List<string>();
    }
}
