using System;

namespace Wolpope.Models
{
    /// <summary>
    /// Элемент списка исключенных (не понравившихся) обоев.
    /// Хранит имя файла, дату добавления и путь к метафайлу без сохранения самого изображения.
    /// </summary>
    public class DislikedItem
    {
        public string FileName { get; set; } = "";
        public DateTime DateAdded { get; set; }
        public string FilePath { get; set; } = "";

        public string DisplayDate => DateAdded.ToString("yyyy-MM-dd HH:mm");
    }
}
