using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace Resonance.Expedition.EditorTools
{
    /// <summary>
    /// Screenwriter validation dashboard: loads the whole expedition library through the
    /// real runtime path (ExpeditionLibrary.LoadFromResources, which runs ValidateReferences),
    /// shows per-collection counts, load/reference errors, and buttons that open the
    /// matching JSON editor. Menu: Rezonance/Expedition Editors/Валидация контента
    /// </summary>
    public class ExpeditionValidationWindow : EditorWindow
    {
        ExpeditionLibrary _lib;
        Vector2 _scroll;
        bool _loaded;

        [MenuItem("Rezonance/Expedition Editors/Валидация контента")]
        public static void Show()
        {
            var w = GetWindow<ExpeditionValidationWindow>();
            w.titleContent = new GUIContent("Валидация экспедиций");
            w.minSize = new Vector2(560, 420);
        }

        void OnEnable() { Run(); }

        void Run()
        {
            _lib = ExpeditionLibrary.LoadFromResources();
            _loaded = true;
            Repaint();
        }

        void OnGUI()
        {
            EditorGUILayout.BeginHorizontal(EditorStyles.toolbar);
            if (GUILayout.Button("Перепроверить", EditorStyles.toolbarButton, GUILayout.Width(90))) Run();
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();

            if (!_loaded || _lib == null) { EditorGUILayout.LabelField("Нет данных."); return; }

            _scroll = EditorGUILayout.BeginScrollView(_scroll);

            bool ok = _lib.LoadErrors.Count == 0;
            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.LabelField(ok ? "Статус: OK — библиотека загружается без ошибок"
                                          : "Статус: ОШИБКИ (" + _lib.LoadErrors.Count + ")",
                EditorStyles.boldLabel);
            EditorGUILayout.EndHorizontal();

            if (!ok)
            {
                foreach (var e in _lib.LoadErrors)
                    EditorGUILayout.LabelField("• " + e, EditorStyles.wordWrappedLabel);
                EditorGUILayout.Space();
            }

            EditorGUILayout.LabelField("Счётники загруженных коллекций", EditorStyles.boldLabel);
            DrawCount("Предметы", _lib.Items.Count, "Предметы (10_items)");
            DrawCount("Объекты", _lib.Objects.Count, "Объекты (20_objects)");
            DrawCount("Комнаты", _lib.Rooms.Count, "Комнаты (30_rooms)");
            DrawCount("События", _lib.Events.Count, "События (40_events)");
            DrawCount("Враги", _lib.Enemies.Count, "Враги и встречи (50_enemies)");
            DrawCount("Встречи", _lib.Encounters.Count, "Враги и встречи (50_enemies)");
            DrawCount("Бои", _lib.Combats.Count, "Бои (60_combats)");
            DrawCount("Задания", _lib.Quests.Count, "Задания (70_quests)");
            DrawCount("Экспедиции", _lib.Expeditions.Count, "Экспедиции и узлы (80_expeditions)");

            EditorGUILayout.EndScrollView();
        }

        void DrawCount(string label, int count, string menuSuffix)
        {
            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.LabelField(label, GUILayout.Width(160));
            EditorGUILayout.LabelField(count.ToString(), GUILayout.Width(50));
            if (GUILayout.Button("редактор", GUILayout.Width(80)))
                OpenEditorByMenu(menuSuffix);
            EditorGUILayout.EndHorizontal();
        }

        // the per-file textarea windows were replaced by one structural editor (Этап 6)
        static void OpenEditorByMenu(string suffix)
        {
            Resonance.Verify.ExpeditionStructuralEditor.Open();
        }
    }
}
