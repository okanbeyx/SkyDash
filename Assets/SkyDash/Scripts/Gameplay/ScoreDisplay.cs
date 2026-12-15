using UnityEngine;
using TMPro;
public sealed class ScoreDisplay : MonoBehaviour
{
    [SerializeField] private ObstaclePool obstaclePool;
    private TMP_Text label;
    private int lastScore = -1;
    private void Awake() { label = GetComponent<TMP_Text>(); }
    private void Update()
    {
        if (obstaclePool == null || label == null) return;
        int score = obstaclePool.Score;
        if (score == lastScore) return;
        lastScore = score;
        label.text = score.ToString();
    }
}
