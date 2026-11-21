using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace MoonLauncher.Core.Ui.Tasks
{
    public interface ITaskService
    {
        event EventHandler Changed;

        IReadOnlyList<TaskSnapshot> GetTasks();

        IReadOnlyList<TaskSnapshot> GetActiveTasks();

        IReadOnlyList<TaskSnapshot> GetHistory();

        string Start(string title, Func<TaskWorkContext, Task> work, string detail = null, bool pausable = true);

        bool Pause(string taskId);

        bool Resume(string taskId);

        bool Cancel(string taskId);

        bool Retry(string taskId);

        int ClearEnded();
    }
}
