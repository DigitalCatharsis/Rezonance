// Состояние редактора перед живым прогоном: сцена, Play, есть ли bootstrap.
var sb = new System.Text.StringBuilder();
sb.AppendLine("isPlaying=" + UnityEngine.Application.isPlaying);
var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
sb.AppendLine("scene=" + scene.name + " loaded=" + scene.isLoaded + " path=" + scene.path);
var boot = Rezonance.VN.Bootstrap.GameBootstrap.Instance;
sb.AppendLine("boot=" + (boot == null ? "null" : boot.name));
if (boot != null)
{
    sb.AppendLine("presentation=" + (boot.Presentation == null ? "null" : "ok"));
    sb.AppendLine("voices=" + (boot.Presentation != null && boot.Presentation.Voices != null ? "ok" : "null"));
}
return sb.ToString();
