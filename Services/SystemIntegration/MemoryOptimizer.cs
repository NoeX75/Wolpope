using System;
using Wolpope.Services.Diagnostics;

namespace Wolpope.Services.SystemIntegration
{
    /// <summary>
    /// Оптимизатор оперативной памяти процесса.
    /// Выполняет мягкую сборку мусора без жесткого сброса страниц (EmptyWorkingSet),
    /// удерживая процесс в комфортных ~60-85 МБ (до 100 МБ) для мгновенного разворачивания из трея с 0% CPU.
    /// </summary>
    public static class MemoryOptimizer
    {
        public static void TrimWorkingSet()
        {
            try
            {
                // Мягкая сборка мусора без вытеснения рабочих страниц в файл подкачки
                GC.Collect(1, GCCollectionMode.Optimized);
            }
            catch (Exception ex)
            {
                AppLogger.Warn($"MemoryOptimizer: failed to trim working set: {ex.Message}");
            }
        }
    }
}
