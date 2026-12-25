using Blanketmen.Hypnos.Resource;
using Cysharp.Threading.Tasks;
using System;
using System.Collections.Generic;
using System.Threading;
using UnityEngine;

namespace Blanketmen.Hypnos.UI
{
    public delegate void UiAoHandler(UiBase ui);

    public class UiManager : MonoBehaviour
    {
        public const int CloseOperation = 0;
        public const int OpenOperation = 1;
        public const int AllCanvasRootsId = -1;

        private sealed class Creation
        {
            public readonly Type uiType;
            public readonly string assetId;
            public readonly List<UiAoHandler> callbacks = new List<UiAoHandler>();
            public readonly CancellationTokenSource cancellation = new CancellationTokenSource();

            public Creation(Type uiType, string assetId)
            {
                this.uiType = uiType;
                this.assetId = assetId;
            }
        }

        public static UiManager Instance { get; private set; }
        public static int VisibleUiLayer { get; private set; }
        public static int InvisibleUiLayer { get; private set; }
        public static Rect CanvasSafeArea { get; private set; }

        private static void ReportFailure(Type uiType, string assetId, string reason)
        {
            Logging.Record(LogLevel.Error, Logging.HypnosCategory, nameof(UiManager), "Cannot create UI.",
                ("Type", uiType.ToString()), ("AssetId", assetId), ("Reason", reason));
        }

        [Header("General Settings")]
        [SerializeField] private int visibleUiLayer = 5;
        [SerializeField] private int invisibleUiLayer = 6;
        [SerializeField] private float closedUiSurvivalTime = 30f;

        [Header("Camera Settings")]
        [SerializeField] private Camera canvasCamera;

        [Header("Canvas Roots Settings")]
        [SerializeField] private UiCanvasRootBase[] canvasRoots = Array.Empty<UiCanvasRootBase>();

        private readonly Dictionary<Type, BindingResourceAttribute> uiAttrMap = new Dictionary<Type, BindingResourceAttribute>(107);
        private readonly Dictionary<Type, UiBase> loadedUiMap = new Dictionary<Type, UiBase>(107);
        private readonly Dictionary<Type, Creation> pending = new Dictionary<Type, Creation>();

        private ResourceModule resources;
        private bool isDestroyed;

        private readonly HashSet<UiBase> closedUis = new HashSet<UiBase>();

        private void Awake()
        {
            if (Instance != null)
            {
                Destroy(this);
                return;
            }

            Instance = this;
            DontDestroyOnLoad(this);
        }

        private void OnDestroy()
        {
            isDestroyed = true;
            DestroyAllUis();
            if (this == Instance)
            {
                Instance = null;
            }
        }

        private void Start()
        {
            VisibleUiLayer = visibleUiLayer;
            InvisibleUiLayer = invisibleUiLayer;
            if (canvasRoots.Length > 0)
            {
                CalculateSafeArea();
            }
        }

        private void LateUpdate()
        {
            if (closedUis.Count == 0)
            {
                return;
            }
            List<KeyValuePair<Type, UiBase>> expired = null;
            foreach (KeyValuePair<Type, UiBase> entry in loadedUiMap)
            {
                UiBase ui = entry.Value;
                if (ui == null || !closedUis.Contains(ui))
                {
                    continue;
                }
                if (ui.IsOpen)
                {
                    closedUis.Remove(ui);
                    continue;
                }
                ui.elapsedTimeAfterClosed += GameTimeManager.UnscaledDeltaTime;
                if (ui.elapsedTimeAfterClosed >= closedUiSurvivalTime)
                {
                    (expired ??= new List<KeyValuePair<Type, UiBase>>()).Add(entry);
                }
            }
            if (expired == null)
            {
                return;
            }
            foreach (KeyValuePair<Type, UiBase> entry in expired)
            {
                UiBase ui = entry.Value;
                if (ui != null && closedUis.Remove(ui) && !ui.IsOpen && GetUi(entry.Key) == ui)
                {
                    loadedUiMap.Remove(entry.Key);
                    DestroyUi(ui);
                }
            }
        }

        public void AddClosedUi(UiBase ui)
        {
            if (ui != null && loadedUiMap.ContainsValue(ui))
            {
                closedUis.Add(ui);
            }
        }

        public UiBase GetUi(Type uiType)
        {
            loadedUiMap.TryGetValue(uiType, out UiBase ui);
            return ui != null ? ui : null;
        }

        private BindingResourceAttribute GetBindingResourceAttribute(Type uiType)
        {
            uiAttrMap.TryGetValue(uiType, out BindingResourceAttribute attr);
            if (attr == null)
            {
                attr = Attribute.GetCustomAttribute(uiType, typeof(BindingResourceAttribute)) as BindingResourceAttribute;
                uiAttrMap[uiType] = attr;
            }
            return attr;
        }

        public void CreateUiAsync(Type uiType, Transform parent, UiAoHandler loadedCb)
        {
            UiBase ui = GetUi(uiType);
            if (ui != null)
            {
                loadedCb?.Invoke(ui);
                return;
            }

            BindingResourceAttribute attr = GetBindingResourceAttribute(uiType);
            if (attr == null)
            {
                Logging.Record(LogLevel.Error, Logging.HypnosCategory, nameof(UiManager),
                    "The type does not have BindingResourceAttribute.", ("Type", uiType.ToString()));
                loadedCb?.Invoke(null);
                return;
            }

            if (isDestroyed || resources == null)
            {
                ReportFailure(uiType, attr.AssetId, isDestroyed ? "Manager destroyed" : "Resource module unavailable");
                loadedCb?.Invoke(null);
                return;
            }

            if (pending.TryGetValue(uiType, out Creation existing))
            {
                existing.callbacks.Add(loadedCb);
                return;
            }
            Creation creation = new Creation(uiType, attr.AssetId);
            creation.callbacks.Add(loadedCb);
            pending.Add(uiType, creation);
            LoadUiAsync(creation, parent).Forget();
        }

        public void SetResourceModule(ResourceModule module)
        {
            resources = module;
        }

        private bool IsPending(Creation creation) =>
            pending.TryGetValue(creation.uiType, out Creation current) && current == creation;

        private async UniTask LoadUiAsync(Creation creation, Transform parent)
        {
            UiBase ui = null;
            IAssetHandle<GameObject> handle = null;
            try
            {
                ResourceResult<IAssetHandle<GameObject>> result = await resources.LoadAssetAsync<GameObject>(
                    creation.assetId, creation.cancellation.Token);
                handle = result.Value;
                if (!IsPending(creation))
                {
                    return;
                }
                if (result.Failure == ResourceFailure.Canceled)
                {
                    Logging.Record(LogLevel.Info, Logging.HypnosCategory, nameof(UiManager), "UI creation did not complete.",
                        ("Type", creation.uiType.ToString()), ("AssetId", creation.assetId), ("Reason", result.Failure.ToString()));
                    return;
                }
                if (!result.IsSuccess)
                {
                    ReportFailure(creation.uiType, creation.assetId, result.Failure.ToString());
                    return;
                }
                UiBase prefab = handle.Asset.GetComponent<UiBase>();
                if (prefab == null)
                {
                    ReportFailure(creation.uiType, creation.assetId, "Missing UiBase");
                    return;
                }

                ui = Instantiate(prefab, parent, false);
                HoldUntilDestroyedAsync(creation.uiType, ui, handle).Forget();
                handle = null;
                if (!IsPending(creation))
                {
                    Destroy(ui.gameObject);
                    return;
                }
                ui.OnCreate();
                if (!IsPending(creation))
                {
                    DestroyUi(ui);
                    return;
                }
                loadedUiMap[creation.uiType] = ui;
            }
            catch (Exception error)
            {
                if (ui != null)
                {
                    DestroyUi(ui);
                    ui = null;
                }
                ReportFailure(creation.uiType, creation.assetId, error.ToString());
            }
            finally
            {
                try
                {
                    handle?.Release();
                }
                finally
                {
                    if (IsPending(creation))
                    {
                        pending.Remove(creation.uiType);
                        creation.cancellation.Dispose();
                        Notify(creation, ui);
                    }
                }
            }
        }

        private void Notify(Creation creation, UiBase ui)
        {
            foreach (UiAoHandler callback in creation.callbacks)
            {
                try
                {
                    // A previous callback may have destroyed or replaced this instance.
                    callback?.Invoke(ui != null && GetUi(creation.uiType) == ui ? ui : null);
                }
                catch (Exception error)
                {
                    Logging.Record(LogLevel.Error, Logging.HypnosCategory, nameof(UiManager), "UI callback failed.",
                        ("Type", creation.uiType.ToString()), ("AssetId", creation.assetId), ("Error", error.ToString()));
                }
            }
        }

        private async UniTask HoldUntilDestroyedAsync(Type uiType, UiBase ui, IAssetHandle<GameObject> handle)
        {
            GameObject instance = ui.gameObject;
            await UniTask.WaitUntil(() => ui == null);
            closedUis.Remove(ui);
            if (loadedUiMap.TryGetValue(uiType, out UiBase current) && ReferenceEquals(current, ui))
            {
                loadedUiMap.Remove(uiType);
            }
            if (instance != null)
            {
                Destroy(instance);
                await UniTask.WaitUntil(() => instance == null);
            }
            handle.Release();
        }

        private void DestroyUi(UiBase ui)
        {
            if (ui == null)
            {
                return;
            }
            try
            {
                ui.OnRuin();
            }
            catch (Exception error)
            {
                Type type = ui.GetType();
                BindingResourceAttribute binding = GetBindingResourceAttribute(type);
                Logging.Record(LogLevel.Error, Logging.HypnosCategory, nameof(UiManager), "Cannot release UI.",
                    ("Type", type.ToString()), ("AssetId", binding?.AssetId), ("Error", error.ToString()));
            }
            finally
            {
                if (ui != null)
                {
                    Destroy(ui.gameObject);
                }
            }
        }

        public void DestroyAllUis()
        {
            // Reentrant requests belong to a new batch, even during cancellation.
            List<Creation> canceled = new List<Creation>(pending.Values);
            List<UiBase> retired = new List<UiBase>(loadedUiMap.Values);
            pending.Clear();
            loadedUiMap.Clear();
            closedUis.Clear();

            foreach (UiCanvasRootBase root in canvasRoots)
            {
                if (root == null)
                {
                    continue;
                }
                try
                {
                    root.RemoveAllUis();
                }
                catch (Exception error)
                {
                    Logging.ReportException(Logging.HypnosCategory, error);
                }
            }
            foreach (UiBase ui in retired)
            {
                DestroyUi(ui);
            }
            foreach (Creation creation in canceled)
            {
                try
                {
                    creation.cancellation.Cancel();
                }
                catch (Exception error)
                {
                    Logging.ReportException(Logging.HypnosCategory, error);
                }
                creation.cancellation.Dispose();
                Notify(creation, null);
            }
        }

        public void OperateAsync(Type uiType, int op, UiAoHandler completeCb = null)
        {
            BindingResourceAttribute attr = GetBindingResourceAttribute(uiType);
            if (attr == null)
            {
                Logging.Record(LogLevel.Error, Logging.HypnosCategory, nameof(UiManager),
                    "The type does not have BindingResourceAttribute.", ("Type", uiType.ToString()));
                completeCb?.Invoke(null);
                return;
            }

            canvasRoots[attr.RootId].OperateAsync(uiType, op, completeCb);
        }

        public void OperateAsync(int rootId, int op, UiAoHandler completeCb = null)
        {
            if (rootId != AllCanvasRootsId)
            {
                canvasRoots[rootId].OperateAsync(op, completeCb);
                return;
            }

            for (int i = 0; i < canvasRoots.Length; ++i)
            {
                canvasRoots[i].OperateAsync(op, completeCb);
            }
        }

        private void CalculateSafeArea()
        {
            Rect safeArea = Screen.safeArea;
            Vector2 screenSize = EnvironmentManager.ScreenResolution;
            Rect safeAreaRatio = new Rect(
                safeArea.x / screenSize.x,
                safeArea.y / screenSize.y,
                safeArea.width / screenSize.x,
                safeArea.height / screenSize.y);

            Vector2 canvasSize = (canvasRoots[0].transform as RectTransform).sizeDelta;
            CanvasSafeArea = new Rect(
                canvasSize.x * safeAreaRatio.x,
                canvasSize.y * safeAreaRatio.y,
                canvasSize.x * safeAreaRatio.width,
                canvasSize.y * safeAreaRatio.height);

            Logging.Debug(LogLevel.Verbose, Logging.HypnosCategory, nameof(UiManager), "Calculated canvas safe area.",
                (nameof(CanvasSafeArea), CanvasSafeArea.ToString()));
        }
    }
}
