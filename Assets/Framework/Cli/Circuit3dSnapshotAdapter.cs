using System;
using System.Collections;
using System.Reflection;
using Framework.Utils;
using UnityEngine;

namespace Framework.Cli
{
    // WHY 反射而不是直接引用：CircuitView3D.asmdef 是 autoReferenced=false 且 Framework.Cli
    //   不能反向依赖实验程序集（K3）；这里只按稳定类型全名 + 方法签名访问，IL2CPP 裁剪由
    //   Assets/link.xml + [Preserve] 保住。
    /// <summary>3D 电路快照/事件适配器：反射发现 CircuitView3D.Circuit3DController 并注入 CLI。</summary>
    public sealed class Circuit3dSnapshotAdapter : ICliSnapshotSource
    {
        public const string ControllerTypeName = "CircuitView3D.Circuit3DController";

        static Type controllerType;
        static PropertyInfo isReadyProperty;
        static PropertyInfo eventBusProperty;
        static MethodInfo snapshotJsonMethod;
        static MethodInfo operateMethod;
        static MethodInfo drainEventsMethod;

        /// <summary>ICliSnapshotSource：把当前 3D 快照 JSON 注入 CliSnapshot.Circuit3dJson。</summary>
        public CliSnapshot Capture()
        {
            return new CliSnapshot
            {
                Phase = null,
                Playing = Application.isPlaying,
                Circuit3dJson = CaptureJson(),
            };
        }

        /// <summary>当前 3D 快照 JSON；无控制器或未就绪返回 null（state 输出 circuit3d:null）。</summary>
        public static string CaptureJson()
        {
            object controller = FindReadyController();
            if (controller == null) return null;
            try
            {
                MethodInfo method = ResolveSnapshotJson();
                if (method == null) return null;
                string json = method.Invoke(controller, null) as string;
                if (string.IsNullOrEmpty(json) || json == "null") return null;
                return json;
            }
            catch (Exception error)
            {
                Log.Warning("[Cli] circuit3d snapshot failed { reason=" + RootMessage(error) + " }");
                return null;
            }
        }

        /// <summary>调用 3D 控制器的 Operate(id, opKind, out error)，把错误串拆成稳定码与消息。</summary>
        public static bool TryOperate(int elementId, string opKind, out string code, out string message)
        {
            code = "not_ready";
            message = "circuit3d controller is not ready";
            object controller = FindReadyController();
            if (controller == null) return false;
            try
            {
                MethodInfo method = ResolveOperate();
                if (method == null) return false;
                object[] args = { elementId, opKind, null };
                object result = method.Invoke(controller, args);
                if (result is bool && (bool)result)
                {
                    code = "ok";
                    message = string.Empty;
                    return true;
                }
                SplitError(args[2] as string, out code, out message);
                return false;
            }
            catch (Exception error)
            {
                code = "exception";
                message = RootMessage(error);
                return false;
            }
        }

        /// <summary>
        /// 每 0.5s 由 CliAgent 轮询调用：drain Circuit3DEventBus 并逐条 PublishEvent。
        /// 无 CLI 订阅时 PublishEvent 静默丢弃，仿真不被阻塞；队列上限 256 在事件总线侧兜底。
        /// </summary>
        public static void PumpEvents()
        {
            object controller = FindController();
            if (controller == null) return;
            try
            {
                PropertyInfo busProperty = ResolveEventBus();
                if (busProperty == null) return;
                object bus = busProperty.GetValue(controller, null);
                if (bus == null) return;
                MethodInfo drain = ResolveDrainEvents();
                if (drain == null) return;
                IEnumerable entries = drain.Invoke(bus, null) as IEnumerable;
                if (entries == null) return;
                foreach (object entry in entries)
                {
                    if (entry == null) continue;
                    Type entryType = entry.GetType();
                    FieldInfo typeField = entryType.GetField("Type", BindingFlags.Public | BindingFlags.Instance);
                    FieldInfo payloadField = entryType.GetField("PayloadJson", BindingFlags.Public | BindingFlags.Instance);
                    if (typeField == null || payloadField == null) continue;
                    string type = typeField.GetValue(entry) as string;
                    string payload = payloadField.GetValue(entry) as string;
                    if (!string.IsNullOrEmpty(type)) CliAgent.PublishEvent(type, payload);
                }
            }
            catch (Exception error)
            {
                Log.Warning("[Cli] circuit3d event drain failed { reason=" + RootMessage(error) + " }");
            }
        }

        // ---- reflection lookups (stable full name + signatures) ----

        static Type ResolveControllerType()
        {
            if (controllerType != null) return controllerType;
            try
            {
                Type resolved = Type.GetType(ControllerTypeName + ", CircuitView3D");
                if (resolved == null)
                {
                    Assembly[] assemblies = AppDomain.CurrentDomain.GetAssemblies();
                    for (int index = 0; index < assemblies.Length; index++)
                    {
                        Type candidate = assemblies[index].GetType(ControllerTypeName, false);
                        if (candidate != null)
                        {
                            resolved = candidate;
                            break;
                        }
                    }
                }
                controllerType = resolved;
            }
            catch (Exception)
            {
                controllerType = null;
            }
            return controllerType;
        }

        static object FindController()
        {
            Type type = ResolveControllerType();
            if (type == null) return null;
            try
            {
                return UnityEngine.Object.FindObjectOfType(type);
            }
            catch (Exception)
            {
                return null;
            }
        }

        static object FindReadyController()
        {
            object controller = FindController();
            if (controller == null) return null;
            try
            {
                if (isReadyProperty == null)
                    isReadyProperty = controller.GetType().GetProperty("IsReady", BindingFlags.Public | BindingFlags.Instance);
                if (isReadyProperty != null)
                {
                    object ready = isReadyProperty.GetValue(controller, null);
                    if (ready is bool && !(bool)ready) return null;
                }
                return controller;
            }
            catch (Exception)
            {
                return null;
            }
        }

        static MethodInfo ResolveSnapshotJson()
        {
            if (snapshotJsonMethod != null) return snapshotJsonMethod;
            Type type = ResolveControllerType();
            if (type == null) return null;
            snapshotJsonMethod = type.GetMethod("SnapshotJson", BindingFlags.Public | BindingFlags.Instance, null, Type.EmptyTypes, null);
            return snapshotJsonMethod;
        }

        static MethodInfo ResolveOperate()
        {
            if (operateMethod != null) return operateMethod;
            Type type = ResolveControllerType();
            if (type == null) return null;
            operateMethod = type.GetMethod(
                "Operate",
                BindingFlags.Public | BindingFlags.Instance,
                null,
                new[] { typeof(int), typeof(string), typeof(string).MakeByRefType() },
                null);
            return operateMethod;
        }

        static PropertyInfo ResolveEventBus()
        {
            if (eventBusProperty != null) return eventBusProperty;
            Type type = ResolveControllerType();
            if (type == null) return null;
            eventBusProperty = type.GetProperty("EventBus", BindingFlags.Public | BindingFlags.Instance);
            return eventBusProperty;
        }

        static MethodInfo ResolveDrainEvents()
        {
            if (drainEventsMethod != null) return drainEventsMethod;
            PropertyInfo busProperty = ResolveEventBus();
            if (busProperty == null) return null;
            drainEventsMethod = busProperty.PropertyType.GetMethod("DrainEvents", BindingFlags.Public | BindingFlags.Instance, null, Type.EmptyTypes, null);
            return drainEventsMethod;
        }

        static void SplitError(string error, out string code, out string message)
        {
            if (string.IsNullOrEmpty(error))
            {
                code = "exception";
                message = "operation failed";
                return;
            }
            int index = error.IndexOf(':');
            if (index > 0)
            {
                code = error.Substring(0, index).Trim();
                message = error.Substring(index + 1).Trim();
            }
            else
            {
                code = error.Trim();
                message = error.Trim();
            }
            if (string.IsNullOrEmpty(code)) code = "exception";
        }

        static string RootMessage(Exception error)
        {
            if (error == null) return string.Empty;
            if (error is TargetInvocationException && error.InnerException != null) return error.InnerException.Message;
            return error.Message;
        }
    }
}
