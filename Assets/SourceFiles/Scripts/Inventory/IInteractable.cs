namespace DonkaPhiPisa.Inventory
{
    /// <summary>
    /// Anything the player can look at and press E on: items now, later doors, switches, notes...
    /// The object also needs a NetworkIdentity (so the server knows which object you meant)
    /// and a Collider (so the look raycast can hit it).
    /// </summary>
    public interface IInteractable
    {
        /// <summary>Shown after "[E] ", e.g. "Pick up Flashlight". Runs on the local client.</summary>
        string GetPrompt(PlayerInteractor player);

        /// <summary>Whether the prompt should show / E should work right now. Runs on the local client.</summary>
        bool CanInteract(PlayerInteractor player);

        /// <summary>The actual effect. Runs ON THE SERVER only, after the server checked distance.</summary>
        void ServerInteract(PlayerInteractor player);
    }

    /// <summary>
    /// Something E does only on your own screen (e.g. reading a note): the interactor calls LocalInteract instead of
    /// asking the server. Implement it alongside IInteractable (its ServerInteract can do nothing).
    /// </summary>
    public interface ILocalInteractable
    {
        void LocalInteract(PlayerInteractor player);
    }

    /// <summary>
    /// Something with more to say than its E prompt: while you look at it, a small card next to the crosshair shows
    /// <paramref name="title"/> and a few lines (InventoryHUD). The van shop's goods use it to say what they do.
    /// </summary>
    public interface IHasDetails
    {
        /// <summary>Fills in the card; false = no card right now.</summary>
        bool GetDetails(PlayerInteractor player, out string title, out (string text, DetailKind kind)[] lines);
    }

    /// <summary>How a line on a details card is coloured.</summary>
    public enum DetailKind { Normal, Hint, Price, Warning }
}
