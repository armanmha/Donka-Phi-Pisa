using UnityEngine;

namespace DonkaPhiPisa.Objectives.OldPaddle
{
    /// <summary>
    /// One of the four pieces of the old Donka Phi Pisa paddle ("The Old Paddle" objective).
    /// Sits on the piece's world-item prefab next to its WorldItem; the item ids below are what the inventory
    /// and the altar use to tell the pieces apart.
    ///
    /// The paddle is the same picture as the death/revive paddle, cut into: the handle, then the blade split
    /// between the three letters: Donka (the Delta), Phi and Pisa (the Pi). The break lines are jagged and shared between neighbours,
    /// so the pieces fit back together on the altar.
    /// </summary>
    public class PaddlePiece : MonoBehaviour
    {
        public enum Part { Handle = 0, Donka = 1, Phi = 2, Pisa = 3 }

        public const int PieceCount = 4;

        /// <summary>Item ids, indexed by Part.</summary>
        public static readonly string[] ItemIds =
        {
            "paddle_piece_handle",
            "paddle_piece_donka",
            "paddle_piece_phi",
            "paddle_piece_pisa",
        };

        /// <summary>Display names, indexed by Part.</summary>
        public static readonly string[] DisplayNames =
        {
            "Paddle Handle",
            "Donka Piece",
            "Phi Piece",
            "Pisa Piece",
        };

        [Tooltip("Which piece of the paddle this is.")]
        public Part part;

        [Tooltip("Where this piece sits relative to the centre of the whole paddle (metres, paddle lying along +X, " +
                 "letters facing -Z). The altar uses it to put the pieces back together.")]
        public Vector3 assembledOffset;

        public string ItemId => ItemIds[(int)part];

        public static bool IsPieceItem(string itemId) => IndexOf(itemId) >= 0;

        public static int IndexOf(string itemId)
        {
            for (int i = 0; i < ItemIds.Length; i++) if (ItemIds[i] == itemId) return i;
            return -1;
        }
    }
}
