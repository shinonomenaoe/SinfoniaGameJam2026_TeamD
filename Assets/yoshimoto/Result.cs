using DG.Tweening;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class Result : MonoBehaviour
{
    public static Result Instance { get; private set; }
    [SerializeField] TMP_Text _enemysKillText;
    [SerializeField] TMP_Text _scoreText;
    [SerializeField] GameObject _gameObject;
    public void GameOver(int _maxscore)
    {
        _scoreText.text = ("GameOver");
        _gameObject.SetActive(true);
        int currentScore = 0;
        DOTween.To(() => currentScore,x =>
            {
                currentScore = x;
                _enemysKillText.text = currentScore.ToString();
            },_maxscore,3f
        );
    }

    public void GameClear(int _maxscore)
    {
        _scoreText.text = ("GameClear");
        _gameObject.SetActive(true);
        int currentScore = 0;
        DOTween.To(() => currentScore, x =>
        {
            currentScore = x;
            _enemysKillText.text = currentScore.ToString();
        }, _maxscore, 3f
        );
    }
}
