using UnityEngine;
using System.Collections;

public class RandomAnimation : MonoBehaviour
{
    [SerializeField] private Animator animator;

    [SerializeField] private float minWait = 5f;
    [SerializeField] private float maxWait = 15f;

    private IEnumerator Start()
    {
        if (animator == null)
            animator = GetComponent<Animator>();

        while (true)
        {
            // ランダムな時間待機
            float wait = Random.Range(minWait, maxWait);
            yield return new WaitForSeconds(wait);

            // Actionを再生
            animator.SetTrigger("DoKneebends");

            // Actionに切り替わるまで待機
            yield return new WaitUntil(() =>
                animator.GetCurrentAnimatorStateInfo(0)
                        .IsName("Take 001 0"));

            // Idleに戻るまで待機
            yield return new WaitUntil(() =>
                animator.GetCurrentAnimatorStateInfo(0)
                        .IsName("Take 001"));
        }
    }
}
