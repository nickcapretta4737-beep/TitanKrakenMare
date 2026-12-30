using System;
using System.Collections.Generic;
using UnityEngine;

namespace KrakenMare;

// World-gated hooks are installed independently. If a game update changes the
// drill tooltip, for example, it must not remove the field's collision meshes.
internal sealed class Asteroids : IDisposable
{
    private readonly List<IDisposable> hooks = new();

    internal Asteroids()
    {
        try {
            hooks.Add(new AsteroidTerrain());
            hooks.Add(new AsteroidView());
        } catch(Exception e) {
            Dispose();
            Debug.LogError("Kraken Mare orbital terrain could not start. " + e);
            return;
        }
        Start(() => new AsteroidOres(),"veins");
        Start(() => new AsteroidGravity(),"gravity");
        Start(() => new AsteroidDeepMining(),"deep surveys");
        Debug.Log($"Kraken Mare: {AsteroidLayout.Fields.Length} low orbit asteroids, {hooks.Count}/5 orbital modules active.");
    }
    private void Start(Func<IDisposable> install, string name)
    {
        try { hooks.Add(install()); }
        catch(Exception e) { Debug.LogError("Kraken Mare could not enable asteroid "+name+". "+e); }
    }
    public void Dispose()
    {
        for (int i=hooks.Count-1;i>=0;i--) hooks[i].Dispose();
        hooks.Clear();
    }
}
