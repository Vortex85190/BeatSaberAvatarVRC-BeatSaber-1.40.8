using System.Collections.Generic;
using UnityEngine;

namespace VRC2BeatSaber
{
    /// <summary>
    /// Optional helper component that can be attached to an avatar root in Unity
    /// to fine-tune eye viewpoint, Beat Saber hand grip offsets, floor height,
    /// and first-person hidden objects with live Scene View gizmos.
    /// Stripped automatically from the final exported .vrcbs prefab after baking into vrcbs_manifest.json.
    /// </summary>
    [DisallowMultipleComponent]
    public class VrcBsAvatarDescriptor : MonoBehaviour
    {
        [Header("Identité de l'avatar")]
        public string avatarName = "";
        public string author = "";

        [Header("Calibration VR (Beat Saber)")]
        [Tooltip("Position locale des yeux par rapport à la racine de l'avatar (auto-rempli depuis VRCAvatarDescriptor).")]
        public Vector3 viewPosition = new Vector3(0f, 1.55f, 0.08f);

        [Tooltip("Décalage de position de la main gauche pour l'alignement du sabre.")]
        public Vector3 leftHandOffset = Vector3.zero;

        [Tooltip("Décalage de position de la main droite pour l'alignement du sabre.")]
        public Vector3 rightHandOffset = Vector3.zero;

        [Tooltip("Décalage de rotation (Euler) de la main gauche.")]
        public Vector3 leftHandRotationEuler = Vector3.zero;

        [Tooltip("Décalage de rotation (Euler) de la main droite.")]
        public Vector3 rightHandRotationEuler = Vector3.zero;

        [Header("Furry / Morphologie")]
        [Tooltip("Coche si l'avatar a des jambes digitigrades (furry).")]
        public bool isDigitigrade = false;

        [Header("Visibilité 1ère Personne (masqué dans le casque, visible en 3ème personne / Camera2)")]
        public List<Transform> firstPersonHiddenBones = new List<Transform>();
        public List<Renderer> firstPersonHiddenRenderers = new List<Renderer>();

        private void OnDrawGizmosSelected()
        {
            Vector3 worldView = transform.TransformPoint(viewPosition);
            Gizmos.color = new Color(0.2f, 0.9f, 1.0f, 0.9f);
            Gizmos.DrawWireSphere(worldView, 0.03f);
            Gizmos.DrawRay(worldView, transform.forward * 0.18f);

            // Draw ground reference disc
            Gizmos.color = new Color(0.55f, 0.3f, 1.0f, 0.55f);
            Vector3 floorPos = transform.position;
            Gizmos.DrawWireCube(floorPos, new Vector3(0.6f, 0.005f, 0.6f));
        }
    }
}
