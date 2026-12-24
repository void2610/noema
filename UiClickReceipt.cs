using UnityEngine;
using UnityEngine.EventSystems;

namespace Void2610.Noema
{
    /// <summary>
    /// 実入力のクリックが届いたかを確かめるため、クリックを受ける GameObject に押す間だけ付ける受け取りの印
    /// </summary>
    [AddComponentMenu("")]
    internal sealed class UiClickReceipt : MonoBehaviour, IPointerClickHandler
    {
        public bool Received { get; private set; }

        public void OnPointerClick(PointerEventData eventData) => Received = true;
    }
}
