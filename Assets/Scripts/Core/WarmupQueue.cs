using System;

namespace CS2Prototype.Core
{
    public enum WarmupState { Idle, Searching, InWarmupArena, MatchFound, Transitioning }

    public class WarmupQueueMachine
    {
        public WarmupState State { get; private set; } = WarmupState.Idle;

        public void StartSearching() => State = WarmupState.Searching;
        public void EnterWarmupArena() => State = WarmupState.InWarmupArena;
        public void MatchFound() => State = WarmupState.MatchFound;
        public void Transition() => State = WarmupState.Transitioning;
        public void Reset() => State = WarmupState.Idle;

        public bool CanPlayLocally => State == WarmupState.Searching || State == WarmupState.InWarmupArena;
    }
}