using System.Collections.Generic;
using System.Linq;
using NotePath.Models;

namespace NotePath.Data;

public static class CurriculumRegistry
{
    private static List<ModuleDefinition>? _modules;
    private static Dictionary<int, LessonDefinition>? _lessonById;

    public static IReadOnlyList<ModuleDefinition> Modules
    {
        get
        {
            EnsureInitialized();
            return _modules!;
        }
    }

    public static int TotalLessons
    {
        get
        {
            EnsureInitialized();
            return _lessonById!.Count;
        }
    }

    public static LessonDefinition? GetLessonById(int id)
    {
        EnsureInitialized();
        return _lessonById!.TryGetValue(id, out var lesson) ? lesson : null;
    }

    public static ModuleDefinition? GetModuleById(int moduleId)
    {
        EnsureInitialized();
        return _modules!.FirstOrDefault(m => m.Id == moduleId);
    }

    public static bool IsLessonUnlocked(int lessonId, HashSet<int> completedIds)
    {
        if (lessonId <= 1) return true;
        // Урок открыт, если пройден предыдущий (последовательный путь как в Duolingo)
        return completedIds.Contains(lessonId - 1) || completedIds.Contains(lessonId);
    }

    public static LessonDefinition GetNextRecommendedLesson(HashSet<int> completedIds)
    {
        EnsureInitialized();
        foreach (var mod in _modules!)
        {
            foreach (var lesson in mod.Lessons)
            {
                if (!completedIds.Contains(lesson.Id))
                {
                    return lesson;
                }
            }
        }
        return _modules![^1].Lessons[^1];
    }

    private static void EnsureInitialized()
    {
        if (_modules != null) return;

        var list = new List<ModuleDefinition>(10);
        list.AddRange(CurriculumDataPart1.BuildModules1To5());
        list.AddRange(CurriculumDataPart2.BuildModules6To10());

        _modules = list;
        _lessonById = new Dictionary<int, LessonDefinition>(128);
        foreach (var m in list)
        {
            foreach (var l in m.Lessons)
            {
                _lessonById[l.Id] = l;
            }
        }
    }
}