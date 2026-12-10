#if KKS
using System;
using HarmonyLib;
using MonoMod.RuntimeDetour;
using UnityEngine;

namespace KKAPI.Utilities
{
    /// <summary>
    /// Utility methods for working with meshes.
    /// </summary>
    public static class MeshUtils
    {
        private static NativeDetour _canAccessDetour;
        private static int _readAccessDepth;
        private static bool _readAccessFailed;

        /// <summary>
        /// Runs <paramref name="action"/> with <paramref name="mesh"/> readable, even if it is marked as not readable
        /// (isReadable == false, which is the case for many meshes in KKS). Inside the action, mesh data can be read
        /// (vertices, normals, uv, triangles, blendshapes, ...) and copied, e.g. with Object.Instantiate.
        /// <para>
        /// While the action runs, <b>every</b> mesh is readable, not only <paramref name="mesh"/>: the read check is lifted globally
        /// and restored right after. Keep the action short and do not yield or wait inside it. Main thread only.
        /// </para>
        /// <para>
        /// If the mesh is readable already, the action is run directly.
        /// </para>
        /// </summary>
        /// <param name="mesh">Mesh to read.</param>
        /// <param name="action">Code that reads the mesh.</param>
        public static void WithReadAccess(this Mesh mesh, Action<Mesh> action)
        {
            if (action == null) throw new ArgumentNullException(nameof(action));
            if (mesh == null || mesh.isReadable)
            {
                action(mesh);
                return;
            }
            using (ForceReadable())
                action(mesh);
        }

        /// <summary>
        /// Same as <see cref="WithReadAccess(Mesh, Action{Mesh})"/>, returning a value, e.g.
        /// <c>var vertices = mesh.WithReadAccess(m => m.vertices);</c>
        /// </summary>
        /// <param name="mesh">Mesh to read.</param>
        /// <param name="func">Code that reads the mesh.</param>
        /// <returns>The value returned by <paramref name="func"/>.</returns>
        public static T WithReadAccess<T>(this Mesh mesh, Func<Mesh, T> func)
        {
            if (func == null) throw new ArgumentNullException(nameof(func));
            if (mesh == null || mesh.isReadable) return func(mesh);
            using (ForceReadable())
                return func(mesh);
        }

        /// <summary>
        /// Makes every mesh readable until the returned object is disposed, for reading several meshes at once:
        /// <c>using (MeshUtils.ForceReadable()) { ... }</c>
        /// <para>
        /// Scopes can be nested; the read check is restored when the outermost scope is disposed.
        /// Keep the scope short and do not yield or wait inside it. Main thread only.
        /// </para>
        /// <para>
        /// Plugins should use this instead of their own detour of Mesh.canAccess: there can only be one NativeDetour
        /// on a method, and several of them undone in the wrong order leave the method patched or unpatched at random.
        /// </para>
        /// </summary>
        public static IDisposable ForceReadable()
        {
            if (_readAccessDepth++ == 0) ApplyReadAccess();
            return new ReadAccessScope();
        }

        /// <summary>
        /// True while a <see cref="ForceReadable"/> scope (or <see cref="WithReadAccess(Mesh, Action{Mesh})"/>) is active
        /// and meshes are readable.
        /// </summary>
        public static bool IsForcingReadable => _readAccessDepth > 0 && _canAccessDetour != null && _canAccessDetour.IsApplied;

        private static void ApplyReadAccess()
        {
            if (_readAccessFailed) return;
            try
            {
                if (_canAccessDetour == null)
                {
                    var target = AccessTools.PropertyGetter(typeof(Mesh), "canAccess");
                    if (target == null) throw new MissingMethodException(nameof(Mesh), "get_canAccess");
                    _canAccessDetour = new NativeDetour(target, AccessTools.Method(typeof(MeshUtils), nameof(CanAccessReplacement)),
                                                        new NativeDetourConfig { ManualApply = true });
                }
                _canAccessDetour.Apply();
            }
            catch (Exception ex)
            {
                _readAccessFailed = true;
                KoikatuAPI.Logger.LogError($"Failed to make meshes readable, {nameof(MeshUtils)}.{nameof(ForceReadable)} will have no effect: {ex}");
            }
        }

        private static void UndoReadAccess()
        {
            if (_canAccessDetour == null || !_canAccessDetour.IsApplied) return;
            try
            {
                _canAccessDetour.Undo();
            }
            catch (Exception ex)
            {
                KoikatuAPI.Logger.LogError($"Failed to restore the mesh read check: {ex}");
            }
        }

        // Replaces the internal instance getter Mesh.canAccess
        private static bool CanAccessReplacement(Mesh self) => true;

        private sealed class ReadAccessScope : IDisposable
        {
            private bool _disposed;

            public void Dispose()
            {
                if (_disposed) return;
                _disposed = true;
                if (--_readAccessDepth == 0) UndoReadAccess();
            }
        }
    }
}
#endif
