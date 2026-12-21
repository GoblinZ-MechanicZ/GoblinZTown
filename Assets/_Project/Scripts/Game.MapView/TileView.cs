using UnityEngine;

namespace Game.MapView
{
    public sealed class TileView : MonoBehaviour
    {
        public SpriteRenderer tileRenderer;
        public SpriteRenderer roadRenderer;

        /// <summary>Врата на входе в долину: включаются только на клетках входов.</summary>
        public SpriteRenderer gateRenderer;

        public int x;
        public int y;
        public float animPhase;
    }
}
