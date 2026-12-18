using UnityEngine;

namespace TownProto
{
    /// <summary>车把上的碰撞体。准星对着它时提示「E 握住车把」。</summary>
    public class CartHandle : MonoBehaviour
    {
        public Cart cart;
        [Tooltip("0 = 左把手，1 = 右把手")] public int index;
    }
}
