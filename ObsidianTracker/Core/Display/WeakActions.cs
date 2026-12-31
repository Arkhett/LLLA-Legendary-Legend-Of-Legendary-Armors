// A list of actions that does not keep their owners in memory.
// Used by buttons that relabel themselves when a shared setting changes: Blish's ClearChildren only detaches controls, it never disposes them.
using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace LLLA.Core
{
    /// <summary>Actions tied to an owner: an action runs as long as something else keeps its owner alive, and goes with it.</summary>
    public sealed class WeakActions
    {
        private readonly List<WeakReference<object>> _owners = new List<WeakReference<object>>();
        private readonly ConditionalWeakTable<object, Action> _actions = new ConditionalWeakTable<object, Action>();

        /// <summary>Owners still listed, dead ones included until the next <see cref="Add"/> or <see cref="Run"/>.</summary>
        public int Count => _owners.Count;

        /// <summary>Runs <paramref name="action"/> on every <see cref="Run"/> while <paramref name="owner"/> lives. The action may use the owner.</summary>
        public void Add(object owner, Action action)
        {
            Prune();
            _actions.Add(owner, action);
            _owners.Add(new WeakReference<object>(owner));
        }

        /// <summary>Drops the action of <paramref name="owner"/>.</summary>
        public void Remove(object owner)
        {
            _actions.Remove(owner);
            Prune();
        }

        /// <summary>Runs the action of every owner still alive.</summary>
        public void Run()
        {
            Prune();
            foreach (var r in _owners.ToArray())
                if (r.TryGetTarget(out var owner) && _actions.TryGetValue(owner, out var action)) action();
        }

        private void Prune() => _owners.RemoveAll(r => !r.TryGetTarget(out var owner) || !_actions.TryGetValue(owner, out _));
    }
}
