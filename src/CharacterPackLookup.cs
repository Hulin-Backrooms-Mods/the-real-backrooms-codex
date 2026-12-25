using System;
using System.Reflection;

namespace HulinCodex
{
    internal sealed class CharacterPackLookup
    {
        private readonly MethodInfo fileFor, loaded, request;

        internal CharacterPackLookup(Assembly assembly)
        {
            var type = assembly.GetType("Backrooms.ContentPacks");
            if (type == null) return;
            var parameter = new[] { typeof(string) };
            const BindingFlags flags = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
            fileFor = type.GetMethod("FileFor", flags, null, parameter, null);
            loaded = type.GetMethod("Loaded", flags, null, parameter, null);
            request = type.GetMethod("Request", flags, null, parameter, null);
        }

        internal bool HasLocalPack(string id)
        {
            return fileFor != null && loaded != null && request != null
                && !string.IsNullOrEmpty(fileFor.Invoke(null, new object[] { id }) as string);
        }

        internal bool Loaded(string id)
        {
            return loaded != null && true.Equals(loaded.Invoke(null, new object[] { id }));
        }

        internal bool Read(string id)
        {
            if (!HasLocalPack(id)) return false;
            // Use the game's normal local content loader, which keeps the parsed pack in memory.
            request.Invoke(null, new object[] { id });
            return Loaded(id);
        }
    }
}
