using DG.Tweening;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class Result : MonoBehaviour
{
    public static Result Instance { get; private set; }
    [SerializeField] TMP_Text _enemysKillText;
    [SerializeField] GameObject _gameOverObject;
    [SerializeField] GameObject _gameClearObject;
    public void GameOver(int _maxscore)
    {
        _gameOverObject.SetActive(true);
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
        _gameClearObject.SetActive(true);
        int currentScore = 0;
        DOTween.To(() => currentScore, x =>
        {
            currentScore = x;
            _enemysKillText.text = currentScore.ToString();
        }, _maxscore, 3f
        );
    }
}
