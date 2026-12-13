using System;
using System.Threading.Tasks;

namespace DialogKit.Mcp;

/// <summary>Runs async work to completion from the synchronous tool interface.</summary>
internal static class Blocking
{
    /// <summary>Runs on the thread pool so a host synchronization context (the Godot main thread) cannot deadlock.</summary>
    public static T Run<T>(Func<Task<T>> work) => Task.Run(work).GetAwaiter().GetResult();
}
