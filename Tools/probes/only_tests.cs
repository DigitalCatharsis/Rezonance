Rezonance.VN.Tools.VNSelfTests.RunFromMenu();
var go = UnityEngine.GameObject.FindObjectsOfType<UnityEngine.EventSystems.EventSystem>(true);
var canv = UnityEngine.Object.FindObjectsOfType<UnityEngine.Canvas>(true);
return "tests done; EventSystems in scene=" + go.Length + ", canvases=" + canv.Length;
