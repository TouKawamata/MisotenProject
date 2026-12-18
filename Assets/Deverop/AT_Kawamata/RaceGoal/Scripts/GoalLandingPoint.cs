using UnityEngine;

// ゴール後の着地点の目印。普通の移動・回転ツールで置く（Yは床の高さ、青い矢印がキャラの正面）。
// 選んでいなくても、キャラの大きさの線と名前をシーンビューに出す。
public sealed class GoalLandingPoint : MonoBehaviour
{
    private const float CharacterHeight = 4.4f;
    private const float ArrowLength = 3f;

    [Tooltip("シーンビューの線の色")]
    [SerializeField] private Color _gizmoColor = Color.yellow;

    public Vector3 Position => transform.position;

    // 傾けて置いても、キャラは床にまっすぐ立たせる。
    public Quaternion Rotation => Quaternion.Euler(0f, transform.eulerAngles.y, 0f);

    private void OnDrawGizmos()
    {
        Matrix4x4 previousMatrix = Gizmos.matrix;
        Gizmos.matrix = Matrix4x4.TRS(Position, Rotation, Vector3.one);

        Gizmos.color = _gizmoColor;
        DrawSilhouette();
        DrawCircle(1f);

        Gizmos.color = Color.blue;
        Vector3 tip = new Vector3(0f, 0.05f, ArrowLength);
        Gizmos.DrawLine(new Vector3(0f, 0.05f, 0f), tip);
        Gizmos.DrawLine(tip, tip + new Vector3(-0.5f, 0f, -0.7f));
        Gizmos.DrawLine(tip, tip + new Vector3(0.5f, 0f, -0.7f));

        // 選びやすいように、透明な箱を重ねる（クリックで選択できる）。
        Gizmos.color = Color.clear;
        Gizmos.DrawCube(new Vector3(0f, CharacterHeight * 0.5f, 0f), new Vector3(1.6f, CharacterHeight, 1f));
        Gizmos.matrix = previousMatrix;

#if UNITY_EDITOR
        UnityEditor.Handles.Label(Position + Vector3.up * (CharacterHeight + 0.6f), name);
#endif
    }

    private static void DrawSilhouette()
    {
        var neck = new Vector3(0f, 3.5f, 0f);
        var hip = new Vector3(0f, 2.1f, 0f);
        Gizmos.DrawWireSphere(new Vector3(0f, 3.95f, 0f), 0.45f);
        Gizmos.DrawLine(neck, hip);
        foreach (float side in new[] { -1f, 1f })
        {
            var shoulder = new Vector3(0.65f * side, 3.3f, 0f);
            Gizmos.DrawLine(neck, shoulder);
            Gizmos.DrawLine(shoulder, new Vector3(0.85f * side, 1.9f, 0f));
            Gizmos.DrawLine(hip, new Vector3(0.45f * side, 0f, 0f));
        }
    }

    private static void DrawCircle(float radius)
    {
        const int Segments = 24;
        Vector3 previous = new Vector3(0f, 0.05f, radius);
        for (int i = 1; i <= Segments; i++)
        {
            float angle = i * Mathf.PI * 2f / Segments;
            var next = new Vector3(Mathf.Sin(angle) * radius, 0.05f, Mathf.Cos(angle) * radius);
            Gizmos.DrawLine(previous, next);
            previous = next;
        }
    }
}
