using System.Reflection;
using System.Text;

namespace PlayOrder.Game;

/// <summary>
/// Read the route currently displayed by CombatSolver without a hard assembly reference.
/// The solver exposes CurrentResultForBugReport / SerializeRoute as internal members; reflection
/// is used so PlayOrder still loads when CombatSolver is absent or updated.
/// </summary>
public static class SolverLiveBridge
{
    public static bool TryGetCurrentRouteJson(out string json, out string error)
    {
        json = "";
        error = "";
        try
        {
            Type? controller = AppDomain.CurrentDomain.GetAssemblies()
                .Select(a => a.GetType("CombatSolver.SolverController", throwOnError: false))
                .FirstOrDefault(t => t != null);
            if (controller == null)
            {
                error = "没有找到 CombatSolver.SolverController（求解器 mod 未加载或版本不兼容）。";
                return false;
            }

            var property = controller.GetProperty(
                "CurrentResultForBugReport",
                BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            if (property == null)
            {
                error = "CombatSolver 没有 CurrentResultForBugReport 属性（版本不兼容）。";
                return false;
            }

            var result = property.GetValue(null);
            if (result == null)
            {
                error = "求解器当前还没有路线（先让它完成一次搜索）。";
                return false;
            }

            var assembly = controller.Assembly;
            var cacheType = assembly.GetType("CombatSolver.SolvedRouteCache", throwOnError: false);
            var serializer = cacheType?.GetMethod(
                "SerializeRoute",
                BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            if (serializer == null)
            {
                error = "CombatSolver 没有 SolvedRouteCache.SerializeRoute（版本不兼容）。";
                return false;
            }

            if (serializer.Invoke(null, new[] { result }) is not byte[] bytes)
            {
                error = "求解器路线序列化没有返回字节。";
                return false;
            }

            json = Encoding.UTF8.GetString(bytes);
            return true;
        }
        catch (Exception ex)
        {
            error = "读取求解器当前路线失败：" + (ex.InnerException?.Message ?? ex.Message);
            return false;
        }
    }
}
