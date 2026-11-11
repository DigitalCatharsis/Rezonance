// Forces the editor to notice the edited scripts and reports what it is doing about them.
UnityEditor.AssetDatabase.Refresh();
UnityEditor.Compilation.CompilationPipeline.RequestScriptCompilation();
return "refresh+request sent, isCompiling=" + UnityEditor.EditorApplication.isCompiling +
       ", isPlaying=" + UnityEditor.EditorApplication.isPlaying;
