using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace CommandRing
{
    internal sealed class InstalledApp
    {
        internal readonly string Id;
        internal readonly string Name;
        internal InstalledApp(string id,string name) { Id=id; Name=name; }
    }

    // Only the Windows AppsFolder is queried. IDs are opaque and never command-line arguments.
    internal static class InstalledApps
    {
        internal const string Kind = "startapp";
        internal const int NameLimit = 120;
        const string AppsFolder = "shell:::{4234d49b-0245-4df3-b780-3893943456e1}";
        const int CatalogLimit = 4096;
        static readonly Regex PackageId = new Regex(@"^[a-zA-Z0-9._-]+_[a-zA-Z0-9]{13}![a-zA-Z0-9.]+$",
            RegexOptions.CultureInvariant);

        internal static bool IsId(string id) =>
            !string.IsNullOrEmpty(id) && id.Length<=128 &&
            id.All(c=>c>='0'&&c<='9' || c>='A'&&c<='Z' || c>='a'&&c<='z' ||
                      c=='.' || c=='_' || c=='-' || c=='!' || c=='{' || c=='}');

        internal static bool IsName(string name) =>
            !string.IsNullOrWhiteSpace(name) && name.Length<=NameLimit && !name.Any(char.IsControl);

        internal static InstalledApp[] Filter(IEnumerable<InstalledApp> source,string query)
        {
            string text=(query??"").Trim();
            var comparison=CultureInfo.CurrentCulture.CompareInfo;
            return source.Where(app=>app!=null && IsId(app.Id) && IsName(app.Name))
                .GroupBy(app=>app.Id,StringComparer.Ordinal).Where(group=>group.Count()==1).Select(group=>group.First())
                .Where(app=>text.Length==0 || comparison.IndexOf(app.Name,text,CompareOptions.IgnoreCase|CompareOptions.IgnoreNonSpace)>=0)
                .OrderBy(app=>app.Name,StringComparer.CurrentCultureIgnoreCase).ThenBy(app=>app.Id,StringComparer.Ordinal).ToArray();
        }

        internal static Task<InstalledApp[]> LoadAsync() => OnSta(() => WithItems((items,count)=>
        {
            var entries=new List<InstalledApp>(count);
            for (int i=0;i<count;i++)
            {
                object item=null;
                try
                {
                    item=Call(items,"Item",BindingFlags.InvokeMethod,i);
                    var entry=Read(item);
                    if(entry!=null)entries.Add(entry);
                }
                catch(Exception e) when (IsShellError(e)) { /* A missing/corrupt registration does not hide other apps. */ }
                finally { Release(item); }
            }
            return Filter(entries,"");
        }));

        internal static Task<bool> LaunchAsync(string id)
        {
            if(!IsId(id))return Task.FromResult(false);
            return OnSta(() =>
            {
                try
                {
                    return WithItems((items,count) =>
                    {
                        object exact=null;
                        try
                        {
                            for (int i=0;i<count;i++)
                            {
                                object item=null;
                                try
                                {
                                    item=Call(items,"Item",BindingFlags.InvokeMethod,i);
                                    var entry=Read(item);
                                    if(entry==null || !string.Equals(entry.Id,id,StringComparison.Ordinal))continue;
                                    if(exact!=null)return false; // Do not guess if the catalog is ambiguous.
                                    exact=item;
                                    item=null;
                                }
                                catch(Exception e) when (IsShellError(e)) { /* Not a selectable item. */ }
                                finally { Release(item); }
                            }
                            if(exact==null)return false;
                            if(PackageId.IsMatch(id))return ActivatePackage(id);
                            // The exact enumerated object handles its own registered default action.
                            // No ParseName, executable string, verb or parameters from settings are used.
                            Call(exact,"InvokeVerb",BindingFlags.InvokeMethod|BindingFlags.OptionalParamBinding,Type.Missing);
                            return true;
                        }
                        finally { Release(exact); }
                    });
                }
                catch(Exception e) when (IsShellError(e)) { return false; }
            });
        }

        static InstalledApp Read(object item)
        {
            if(item==null)return null;
            // Windows documents AppsFolder item.Path as the AppUserModelID.
            string id=Call(item,"Path",BindingFlags.GetProperty) as string;
            string name=(Call(item,"Name",BindingFlags.GetProperty) as string)?.Trim();
            if(!IsId(id) || !IsName(name))return null;
            return new InstalledApp(id,name);
        }

        static T WithItems<T>(Func<object,int,T> read)
        {
            object shell=null, folder=null, items=null;
            try
            {
                var appType=Type.GetTypeFromProgID("Shell.Application",true);
                shell=Activator.CreateInstance(appType);
                folder=Call(shell,"NameSpace",BindingFlags.InvokeMethod,AppsFolder);
                if(folder==null)throw new InvalidOperationException("Windows AppsFolder unavailable.");
                items=Call(folder,"Items",BindingFlags.InvokeMethod);
                if(items==null)throw new InvalidOperationException("Windows AppsFolder list unavailable.");
                int count=Convert.ToInt32(Call(items,"Count",BindingFlags.GetProperty),CultureInfo.InvariantCulture);
                if(count<0 || count>CatalogLimit)throw new InvalidOperationException("Windows AppsFolder count out of range.");
                return read(items,count);
            }
            finally
            {
                Release(items);
                Release(folder);
                Release(shell);
            }
        }

        static Task<T> OnSta<T>(Func<T> work)
        {
            var result=new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
            var worker=new Thread(() =>
            {
                try { result.TrySetResult(work()); }
                catch(Exception e) { result.TrySetException(e); }
            }) { IsBackground=true, Name="Command Ring · Windows AppsFolder" };
            worker.SetApartmentState(ApartmentState.STA);
            worker.Start();
            return result.Task;
        }

        static object Call(object instance,string method,BindingFlags flags,params object[] args) =>
            instance.GetType().InvokeMember(method,flags,null,instance,args,CultureInfo.InvariantCulture);

        static void Release(object instance)
        {
            if(instance!=null && Marshal.IsComObject(instance))Marshal.ReleaseComObject(instance);
        }

        internal static bool IsShellError(Exception e) => e is COMException || e is TargetInvocationException ||
            e is MissingMemberException || e is InvalidOperationException || e is UnauthorizedAccessException ||
            e is InvalidCastException || e is ArgumentException;

        [ComImport,Guid("2E941141-7F97-4756-BA1D-9DECDE894A3D"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IApplicationActivationManager
        {
            [PreserveSig]
            int ActivateApplication([MarshalAs(UnmanagedType.LPWStr)] string appUserModelId,
                [MarshalAs(UnmanagedType.LPWStr)] string arguments,uint options,out uint processId);
        }

        static bool ActivatePackage(string exactId)
        {
            var type=Type.GetTypeFromCLSID(new Guid("45BA127D-10A8-46EA-8AB7-56EA9078943C"),true);
            object activation=Activator.CreateInstance(type);
            try
            {
                // A normal Windows activation, with no supplied arguments.
                var manager=(IApplicationActivationManager)activation;
                return manager.ActivateApplication(exactId,null,0,out _)>=0;
            }
            finally { Release(activation); }
        }
    }
}
