// EduCatchQuiz2D.cs
// ВЕРСИЯ 4.6: Идеальная + Исправлен баг зависания + Исправлена видимость кнопки СТАРТ + Добавлен экран результатов.
// Положи файл в Assets/, создай пустую сцену, добавь пустой GameObject и повесь этот скрипт.
// Unity 2021+ / Unity 6. Никаких ассетов. Всё создаётся программно.
using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;

public class EduCatchQuiz2D : MonoBehaviour
{
    #region Конфигурация и константы
    // -------- Размеры --------
    const int BASE_WIDTH = 720;
    const int BASE_HEIGHT = 1280;
    const int PLAYFIELD_MARGIN = 24;
    const int TOP_PANEL = 200;
    const int BOTTOM_PANEL = 180;
    const int PLAYER_W = 160, PLAYER_H = 54;
    const int ANSWER_W = 300, ANSWER_H = 96;
    const int BONUS_SIZE = 80;

    // -------- Параметры игры --------
    const float PLAYER_SPEED = 1400f;
    const float PLAYER_ACCEL = 18f;
    const float ANSWER_FALL_SPEED = 300f;
    const float ANSWER_SPEED_PER_QUESTION = 10f;
    const float QUESTION_GAP_TIME = 0.7f;
    const float BONUS_CHANCE = 0.35f;
    const int MAX_LIVES = 3;

    // -------- Цветовая схема --------
    readonly Color COLOR_BG_TOP = new(0.07f, 0.08f, 0.11f);
    readonly Color COLOR_BG_BOTTOM = new(0.10f, 0.11f, 0.15f);
    readonly Color COLOR_PLAYFIELD = new(0.11f, 0.12f, 0.16f);
    readonly Color COLOR_PLAYER = new(0.30f, 0.85f, 0.55f);
    readonly Color COLOR_ANSWER_NEUTRAL = new(0.45f, 0.5f, 0.6f);
    readonly Color COLOR_FLASH_CORRECT = new(0.6f, 1f, 0.6f);
    readonly Color COLOR_FLASH_INCORRECT = new(1f, 0.5f, 0.5f);
    readonly Color COLOR_BONUS_SLOWMO = new(0.3f, 0.8f, 1f);
    readonly Color COLOR_BONUS_SHIELD = new(0.9f, 0.9f, 0.4f);
    readonly Color COLOR_BONUS_2X = new(1f, 0.6f, 0.3f);
    #endregion

    #region Состояния и переменные
    enum GameState { Ready, Playing, Paused, GameOver, Animating }
    GameState state = GameState.Ready;

    // --- UI ---
    RectTransform playfield;
    Text questionText, scoreText, bestText, livesText, footerHint, comboText;
    Button startBtn, pauseBtn, restartBtn;
    RectTransform player, bonusUIPanel;
    Image playerImg;
    float playerVelX = 0f;
    float inputAxis = 0f;

    // --- UI экрана "Game Over" ---
    GameObject gameOverPanel;
    Text gameOverScoreText, gameOverBestText, gameOverStatsText, gameOverEncouragementText;


    // --- Объекты ---
    class FallingObject { public RectTransform rt; }
    class FallingAnswer : FallingObject { public bool isCorrect; public float swayOffset, swaySpeed; }
    enum BonusType { SlowMo, Shield, ScoreMultiplier }
    class FallingBonus : FallingObject { public BonusType type; }
    readonly List<FallingAnswer> fallingAnswers = new();
    readonly List<FallingBonus> fallingBonuses = new();

    // --- Вопросы ---
    [Serializable]
    class QA { public string question; public string[] answers; public int correctIndex; }
    readonly List<QA> questionBank = new();
    int questionIndex = -1;
    bool itemsSpawnedForCurrent = false;
    float questionTimer = 0f;

    // --- Счёт, бонусы, комбо ---
    int score = 0, bestScore = 0, lives = MAX_LIVES, correctAnswersCount = 0, questionsAsked = 0;
    int comboCount = 0;
    bool hasShield = false;
    bool isScoreDoubled = false;

    // --- Поощрения ---
    readonly string[] encouragements = new[] { "Отличная работа!", "Так держать!", "Ты молодец!", "Супер результат!", "В следующий раз будет ещё лучше!", "Неплохо!", "Великолепно!" };


    // --- Сервис ---
    Sprite whiteSprite;
    System.Random rng = new();
    List<Particle> particles = new();
    Coroutine slowMoCoroutine;
    #endregion

    #region Инициализация
    void Awake()
    {
        Application.targetFrameRate = 120;
        if (Camera.main == null)
        {
            var camGO = new GameObject("Main Camera") { tag = "MainCamera" };
            var cam = camGO.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.06f, 0.07f, 0.09f);
            cam.orthographic = true;
        }

        CreateCoreInfrastructure();
        CreateUI();
        CreatePlayer();
        BuildQuestionBank();
        LoadBest();

        Canvas.ForceUpdateCanvases();
        SetState(GameState.Ready);
    }
    #endregion

    #region Главный игровой цикл
    void Update()
    {
        HandleInput();

        if (state == GameState.Playing)
        {
            UpdateAnswers();
            UpdateBonuses();
            TrySpawnItemsForCurrentQuestion();
        }
        UpdateParticles();
    }

    void LateUpdate()
    {
        if (state == GameState.Playing)
        {
            UpdatePlayerMovement();
        }
    }
    #endregion

    #region Создание UI и сцены
    void CreateCoreInfrastructure()
    {
        var canvasGO = new GameObject("Canvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        var canvas = canvasGO.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        var scaler = canvasGO.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(BASE_WIDTH, BASE_HEIGHT);
        scaler.matchWidthOrHeight = 1f;
        var canvasRT = canvasGO.GetComponent<RectTransform>();

        var tex = new Texture2D(1, 1, TextureFormat.RGBA32, false);
        tex.SetPixel(0, 0, Color.white);
        tex.Apply();
        whiteSprite = Sprite.Create(tex, new Rect(0, 0, 1, 1), new Vector2(0.5f, 0.5f), 100, 0, SpriteMeshType.FullRect);

        var grad = MakeVerticalGradientTexture(4, 512, COLOR_BG_TOP, COLOR_BG_BOTTOM);
        var gradSprite = Sprite.Create(grad, new Rect(0, 0, grad.width, grad.height), new Vector2(0.5f, 0.5f));
        var bgGO = new GameObject("Background", typeof(Image));
        bgGO.transform.SetParent(canvasRT, false);
        var bgImg = bgGO.GetComponent<Image>();
        bgImg.sprite = gradSprite;
        bgImg.type = Image.Type.Sliced;
        var bgRT = bgImg.rectTransform;
        bgRT.anchorMin = Vector2.zero; bgRT.anchorMax = Vector2.one;

        var pfGO = new GameObject("Playfield", typeof(Image));
        pfGO.transform.SetParent(canvasRT, false);
        pfGO.GetComponent<Image>().color = COLOR_PLAYFIELD;
        playfield = pfGO.GetComponent<RectTransform>();
        playfield.anchorMin = Vector2.zero; playfield.anchorMax = Vector2.one;
        playfield.offsetMin = new Vector2(PLAYFIELD_MARGIN, BOTTOM_PANEL);
        playfield.offsetMax = new Vector2(-PLAYFIELD_MARGIN, -TOP_PANEL);

        if (FindObjectOfType<EventSystem>() == null)
            new GameObject("EventSystem", typeof(EventSystem), typeof(StandaloneInputModule));
    }

    void CreateUI()
    {
        var canvasRT = playfield.parent.GetComponent<RectTransform>();
        questionText = CreateText("Question", canvasRT, 30, FontStyle.Bold, Color.white, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -74), new Vector2(700, 120), align: TextAnchor.UpperCenter);
        questionText.horizontalOverflow = HorizontalWrapMode.Wrap;
        scoreText = CreateText("Score", canvasRT, 28, FontStyle.Bold, new Color(0.85f, 1f, 0.85f, 0.96f), new Vector2(0, 1), new Vector2(0, 1), new Vector2(0, 1), new Vector2(16, -16), new Vector2(360, 44), align: TextAnchor.UpperLeft);
        bestText = CreateText("Best", canvasRT, 24, FontStyle.Normal, new Color(0.85f, 0.9f, 1f, 0.9f), new Vector2(1, 1), new Vector2(1, 1), new Vector2(1, 1), new Vector2(-16, -16), new Vector2(360, 44), align: TextAnchor.UpperRight);
        livesText = CreateText("Lives", canvasRT, 28, FontStyle.Bold, new Color(1f, 0.8f, 0.8f, 0.96f), new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -150), new Vector2(300, 44));

        startBtn = CreateButton("Start", canvasRT, "СТАРТ", new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0, BOTTOM_PANEL - 40), new Vector2(260, 70), OnStartClicked);
        pauseBtn = CreateButton("Pause", canvasRT, "ПАУЗА", new Vector2(0, 0), new Vector2(0, 0), new Vector2(0, 0), new Vector2(PLAYFIELD_MARGIN + 130, BOTTOM_PANEL - 40), new Vector2(220, 70), OnPauseClicked);
        restartBtn = CreateButton("Restart", canvasRT, "РЕСТАРТ", new Vector2(1, 0), new Vector2(1, 0), new Vector2(1, 0), new Vector2(-PLAYFIELD_MARGIN - 130, BOTTOM_PANEL - 40), new Vector2(220, 70), OnRestartClicked);

        footerHint = CreateText("Hint", canvasRT, 20, FontStyle.Italic, new Color(1, 1, 1, 0.75f), new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0, 60), new Vector2(680, 44));

        var panelGO = new GameObject("BonusUIPanel", typeof(RectTransform));
        panelGO.transform.SetParent(canvasRT, false);
        bonusUIPanel = panelGO.GetComponent<RectTransform>();
        bonusUIPanel.anchorMin = new Vector2(0.5f, 0); bonusUIPanel.anchorMax = new Vector2(0.5f, 0);
        bonusUIPanel.pivot = new Vector2(0.5f, 0);
        bonusUIPanel.anchoredPosition = new Vector2(0, BOTTOM_PANEL);
        bonusUIPanel.sizeDelta = new Vector2(BASE_WIDTH, 60);

        comboText = CreateText("Combo", canvasRT, 48, FontStyle.Bold, Color.yellow, new Vector2(1, 0), new Vector2(1, 0), new Vector2(1, 0), new Vector2(-40, BOTTOM_PANEL + 70), new Vector2(300, 60), align: TextAnchor.MiddleRight);
        comboText.gameObject.SetActive(false);

        CreateGameOverPanel();
    }

    void CreateGameOverPanel()
    {
        var canvasRT = playfield.parent.GetComponent<RectTransform>();

        var goPanel = new GameObject("GameOverPanel");
        goPanel.transform.SetParent(canvasRT, false);
        var panelRT = goPanel.AddComponent<RectTransform>();
        panelRT.anchorMin = Vector2.zero;
        panelRT.anchorMax = Vector2.one;
        panelRT.offsetMin = Vector2.zero;
        panelRT.offsetMax = Vector2.zero;

        var bgImg = goPanel.AddComponent<Image>();
        bgImg.color = new Color(0, 0, 0, 0.7f); // Затемняющий фон

        var contentHolder = new GameObject("Content").AddComponent<RectTransform>();
        contentHolder.SetParent(panelRT, false);
        contentHolder.sizeDelta = new Vector2(600, 800);

        gameOverEncouragementText = CreateText("Encouragement", contentHolder, 38, FontStyle.Italic, Color.white, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0, 250), new Vector2(580, 60));
        gameOverScoreText = CreateText("GameOverScore", contentHolder, 120, FontStyle.Bold, Color.white, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0, 100), new Vector2(580, 140));
        gameOverBestText = CreateText("GameOverBest", contentHolder, 32, FontStyle.Normal, new Color(0.9f, 0.9f, 1f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0, 0), new Vector2(580, 50));
        gameOverStatsText = CreateText("GameOverStats", contentHolder, 28, FontStyle.Normal, new Color(0.8f, 0.8f, 0.8f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0, -60), new Vector2(580, 50));

        gameOverPanel = goPanel;
        gameOverPanel.SetActive(false);
    }

    void CreatePlayer()
    {
        var go = new GameObject("Player", typeof(Image), typeof(Outline), typeof(Shadow));
        go.transform.SetParent(playfield, false);
        playerImg = go.GetComponent<Image>();
        playerImg.sprite = whiteSprite;
        playerImg.color = COLOR_PLAYER;
        playerImg.type = Image.Type.Sliced;
        go.GetComponent<Outline>().effectColor = new Color(0, 0, 0, 0.6f);
        go.GetComponent<Shadow>().effectColor = new Color(0, 0, 0, 0.35f);
        player = playerImg.rectTransform;
        player.sizeDelta = new Vector2(PLAYER_W, PLAYER_H);
        player.anchorMin = new Vector2(0.5f, 0); player.anchorMax = new Vector2(0.5f, 0);
        player.pivot = new Vector2(0.5f, 0.5f);
        player.anchoredPosition = new Vector2(0, 42);
    }
    #endregion

    #region Логика состояний
    void SetState(GameState newState)
    {
        state = newState;
        Time.timeScale = 1;
        switch (state)
        {
            case GameState.Ready:
                gameOverPanel.SetActive(false);
                startBtn.gameObject.SetActive(true);
                pauseBtn.interactable = false;
                restartBtn.interactable = true;
                ClearAllItems();
                ResetBonusesAndCombo();
                lives = MAX_LIVES;
                score = 0;
                correctAnswersCount = 0;
                questionsAsked = 0;
                questionIndex = -1;
                itemsSpawnedForCurrent = false;
                questionText.text = "Готов?";
                footerHint.text = "Нажми СТАРТ. Ошибка — минус жизнь.";
                UpdateTopBars(true);
                break;
            case GameState.Playing:
                gameOverPanel.SetActive(false);
                startBtn.gameObject.SetActive(false);
                pauseBtn.interactable = true;
                restartBtn.interactable = true;
                footerHint.text = "A/D, ←/→, или тач по краям экрана";
                if (questionIndex == -1) NextQuestion();
                break;
            case GameState.Paused:
                Time.timeScale = 0;
                break;
            case GameState.GameOver:
                startBtn.gameObject.SetActive(false);
                pauseBtn.interactable = false;
                footerHint.text = "Нажми РЕСТАРТ, чтобы начать заново.";
                ShowGameOverUI();
                break;
        }
    }

    void ShowGameOverUI()
    {
        gameOverPanel.SetActive(true);
        gameOverScoreText.text = score.ToString();
        gameOverBestText.text = $"Рекорд: {bestScore}";
        gameOverStatsText.text = $"Верно: {correctAnswersCount} из {questionsAsked}";
        gameOverEncouragementText.text = encouragements[rng.Next(encouragements.Length)];

        StartCoroutine(AnimateScale(gameOverEncouragementText.transform, 0.6f, EaseOutElastic));
        StartCoroutine(AnimateScale(gameOverScoreText.transform, 0.5f, EaseOutElastic));
    }

    void OnStartClicked() { if (state == GameState.Ready || state == GameState.GameOver) SetState(GameState.Playing); }
    void OnPauseClicked() { if (state == GameState.Playing) SetState(GameState.Paused); else if (state == GameState.Paused) SetState(GameState.Playing); }
    void OnRestartClicked() => SetState(GameState.Ready);
    #endregion

    #region Управление и Движение
    void HandleInput()
    {
        inputAxis = 0f;
        if (Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.LeftArrow)) inputAxis = -1f;
        if (Input.GetKey(KeyCode.D) || Input.GetKey(KeyCode.RightArrow)) inputAxis = 1f;
        if (Input.GetMouseButton(0) && !EventSystem.current.IsPointerOverGameObject())
        {
            inputAxis = (Input.mousePosition.x < Screen.width * 0.5f) ? -1f : 1f;
        }
    }

    void UpdatePlayerMovement()
    {
        float targetVel = inputAxis * PLAYER_SPEED;
        playerVelX = Mathf.Lerp(playerVelX, targetVel, 1f - Mathf.Exp(-PLAYER_ACCEL * Time.deltaTime));
        player.anchoredPosition += new Vector2(playerVelX * Time.deltaTime, 0);

        var halfW = playfield.rect.width * 0.5f;
        float minX = -halfW + player.sizeDelta.x * 0.5f;
        float maxX = halfW - player.sizeDelta.x * 0.5f;
        var pos = player.anchoredPosition;
        pos.x = Mathf.Clamp(pos.x, minX, maxX);
        player.anchoredPosition = pos;
    }
    #endregion

    #region Логика Вопросов и Ответов
    void NextQuestion()
    {
        ClearAllItems();
        questionIndex++;
        questionsAsked++;
        if (questionIndex >= questionBank.Count) { Shuffle(questionBank); questionIndex = 0; }

        questionText.text = questionBank[questionIndex].question;
        StartCoroutine(AnimateScale(questionText.transform, 0.4f, EaseOutElastic));

        itemsSpawnedForCurrent = false;
        questionTimer = 0f;
    }

    void TrySpawnItemsForCurrentQuestion()
    {
        if (itemsSpawnedForCurrent) return;
        questionTimer += Time.deltaTime;
        if (questionTimer < QUESTION_GAP_TIME) return;

        SpawnAnswers();
        if (rng.NextDouble() < BONUS_CHANCE) SpawnBonus();

        itemsSpawnedForCurrent = true;
    }

    void SpawnAnswers()
    {
        var q = questionBank[questionIndex];
        float laneWidth = playfield.rect.width / 3f;

        var laneIndices = new List<int> { 0, 1, 2 };
        Shuffle(laneIndices);

        for (int i = 0; i < q.answers.Length; i++)
        {
            int lane = laneIndices[i];
            float xPos = -playfield.rect.width * 0.5f + laneWidth * (lane + 0.5f);

            var ans = CreateImage("Answer", playfield, COLOR_ANSWER_NEUTRAL, new Vector2(ANSWER_W, ANSWER_H));
            ans.gameObject.AddComponent<Outline>().effectColor = new Color(0, 0, 0, 0.5f);

            var rt = ans.rectTransform;
            rt.anchorMin = new Vector2(0.5f, 1); rt.anchorMax = new Vector2(0.5f, 1);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = new Vector2(xPos, ANSWER_H * 0.5f);

            CreateText("Label", rt, 26, FontStyle.Bold, Color.white, Vector2.zero, Vector2.one, Vector2.one * 0.5f, Vector2.zero, rt.sizeDelta - new Vector2(18, 18)).text = q.answers[i];

            StartCoroutine(AnimateScale(rt, 0.3f, EaseOutElastic));

            fallingAnswers.Add(new FallingAnswer
            {
                rt = rt,
                isCorrect = (i == q.correctIndex),
                swayOffset = (float)rng.NextDouble() * 10f,
                swaySpeed = (float)rng.NextDouble() * 1.5f + 1f
            });
        }
    }

    void UpdateAnswers()
    {
        float speed = (ANSWER_FALL_SPEED + ANSWER_SPEED_PER_QUESTION * correctAnswersCount) * Time.timeScale;
        float bottomLimit = -playfield.rect.height - ANSWER_H;

        for (int i = fallingAnswers.Count - 1; i >= 0; i--)
        {
            var a = fallingAnswers[i];
            if (a.rt == null) continue;

            float swayX = Mathf.Sin(Time.time * a.swaySpeed + a.swayOffset) * 20f;
            var pos = a.rt.anchoredPosition;
            pos.y -= speed * Time.deltaTime;
            pos.x = a.rt.anchoredPosition.x + swayX * Time.deltaTime;
            a.rt.anchoredPosition = pos;

            if (RectOverlap(player, a.rt))
            {
                StartCoroutine(HandleAnswerCatch(a));
                return;
            }

            if (a.rt.anchoredPosition.y < bottomLimit)
            {
                if (a.isCorrect)
                {
                    HandleMistake();
                    if (lives > 0)
                    {
                        NextQuestion();
                    }
                }
                Destroy(a.rt.gameObject);
                fallingAnswers.RemoveAt(i);
            }
        }
    }

    IEnumerator HandleAnswerCatch(FallingAnswer caughtAnswer)
    {
        state = GameState.Animating;
        fallingAnswers.Remove(caughtAnswer);

        Color flashColor = caughtAnswer.isCorrect ? COLOR_FLASH_CORRECT : COLOR_FLASH_INCORRECT;
        SpawnParticles(caughtAnswer.rt.position, flashColor, 20);

        if (caughtAnswer.isCorrect)
        {
            comboCount++;
            int points = (isScoreDoubled ? 20 : 10) * comboCount;
            StartCoroutine(AnimateScore(score, score + points));
            score += points;
            correctAnswersCount++;
            if (score > bestScore) { bestScore = score; SaveBest(); }

            StartCoroutine(FlashImage(playerImg, flashColor, 0.3f));
            UpdateComboText();
            if (isScoreDoubled) isScoreDoubled = false;
        }
        else
        {
            HandleMistake();
            StartCoroutine(FlashImage(playerImg, flashColor, 0.3f));
        }
        UpdateBonusUI();

        yield return AnimateScale(caughtAnswer.rt, 0.2f, EaseInQuad, true);
        if (caughtAnswer.rt != null) Destroy(caughtAnswer.rt.gameObject);

        if (lives > 0) { NextQuestion(); SetState(GameState.Playing); }
    }
    #endregion

    #region Логика Бонусов и Комбо
    void SpawnBonus()
    {
        float xPos = (float)(rng.NextDouble() * (playfield.rect.width - BONUS_SIZE)) - (playfield.rect.width * 0.5f - BONUS_SIZE * 0.5f);
        var type = (BonusType)rng.Next(3);
        Color color = type switch { BonusType.SlowMo => COLOR_BONUS_SLOWMO, BonusType.Shield => COLOR_BONUS_SHIELD, _ => COLOR_BONUS_2X };

        var bonusImg = CreateImage("Bonus", playfield, color, Vector2.one * BONUS_SIZE);
        var rt = bonusImg.rectTransform;
        rt.anchorMin = new Vector2(0.5f, 1); rt.anchorMax = new Vector2(0.5f, 1);
        rt.anchoredPosition = new Vector2(xPos, BONUS_SIZE * 0.5f);

        string symbol = type switch { BonusType.SlowMo => "⏳", BonusType.Shield => "🛡", _ => "x2" };
        CreateText("symbol", rt, 40, FontStyle.Bold, Color.white, Vector2.zero, Vector2.one, Vector2.one * 0.5f, Vector2.zero, rt.sizeDelta);

        fallingBonuses.Add(new FallingBonus { rt = rt, type = type });
    }

    void UpdateBonuses()
    {
        float speed = (ANSWER_FALL_SPEED * 0.8f) * Time.timeScale;
        for (int i = fallingBonuses.Count - 1; i >= 0; i--)
        {
            var b = fallingBonuses[i];
            if (b.rt == null) continue;

            b.rt.anchoredPosition -= new Vector2(0, speed * Time.deltaTime);

            if (RectOverlap(player, b.rt))
            {
                ActivateBonus(b.type);
                SpawnParticles(b.rt.position, b.rt.GetComponent<Image>().color, 25);
                Destroy(b.rt.gameObject);
                fallingBonuses.RemoveAt(i);
                return;
            }

            if (b.rt.anchoredPosition.y < -playfield.rect.height - BONUS_SIZE)
            {
                Destroy(b.rt.gameObject);
                fallingBonuses.RemoveAt(i);
            }
        }
    }

    void ActivateBonus(BonusType type)
    {
        switch (type)
        {
            case BonusType.SlowMo:
                if (slowMoCoroutine != null) StopCoroutine(slowMoCoroutine);
                slowMoCoroutine = StartCoroutine(SlowMoEffect(5f));
                break;
            case BonusType.Shield: hasShield = true; break;
            case BonusType.ScoreMultiplier: isScoreDoubled = true; break;
        }
        UpdateBonusUI();
    }

    void HandleMistake()
    {
        if (hasShield)
        {
            hasShield = false;
            UpdateBonusUI();
            SpawnParticles(player.position, COLOR_BONUS_SHIELD, 30);
            return;
        }

        lives--;
        UpdateTopBars();
        ResetCombo();
        StartCoroutine(ShakeEffect(0.25f, 12f));
        Handheld.Vibrate();
        if (lives <= 0) SetState(GameState.GameOver);
    }

    void ResetCombo()
    {
        comboCount = 0;
        comboText.gameObject.SetActive(false);
    }

    void UpdateComboText()
    {
        if (comboCount > 1)
        {
            comboText.gameObject.SetActive(true);
            comboText.text = $"x{comboCount}";
            comboText.color = Color.Lerp(Color.yellow, Color.red, (comboCount - 2) / 8f);
            StartCoroutine(AnimateScale(comboText.transform, 0.3f, EaseOutElastic));
        }
    }

    void ResetBonusesAndCombo()
    {
        if (slowMoCoroutine != null) StopCoroutine(slowMoCoroutine);
        Time.timeScale = 1;
        hasShield = false;
        isScoreDoubled = false;
        UpdateBonusUI();
        ResetCombo();
    }

    void UpdateBonusUI()
    {
        foreach (Transform child in bonusUIPanel) Destroy(child.gameObject);
        float offset = 0;
        if (hasShield) AddBonusIconToUI("🛡", COLOR_BONUS_SHIELD, ref offset);
        if (isScoreDoubled) AddBonusIconToUI("x2", COLOR_BONUS_2X, ref offset);
        if (slowMoCoroutine != null) AddBonusIconToUI("⏳", COLOR_BONUS_SLOWMO, ref offset);
    }

    void AddBonusIconToUI(string symbol, Color color, ref float xOffset)
    {
        var iconBg = CreateImage("BonusIcon", bonusUIPanel, color, Vector2.one * 50);
        var rt = iconBg.rectTransform;
        rt.anchorMin = new Vector2(0.5f, 0.5f); rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = new Vector2(xOffset, 0);
        CreateText(symbol, rt, 28, FontStyle.Bold, Color.white, Vector2.zero, Vector2.one, Vector2.one * 0.5f, Vector2.zero, rt.sizeDelta);
        xOffset += 60;
    }

    IEnumerator SlowMoEffect(float duration)
    {
        Time.timeScale = 0.5f;
        UpdateBonusUI();
        yield return new WaitForSecondsRealtime(duration);
        Time.timeScale = 1f;
        slowMoCoroutine = null;
        UpdateBonusUI();
    }
    #endregion

    #region Визуальные эффекты
    class Particle { public RectTransform rt; public Vector2 velocity; public float life; public Color startColor, endColor; }

    void SpawnParticles(Vector3 worldPos, Color color, int count)
    {
        for (int i = 0; i < count; i++)
        {
            float angle = UnityEngine.Random.Range(0, 360f);
            float speed = UnityEngine.Random.Range(200f, 600f);
            var dir = new Vector2(Mathf.Cos(angle * Mathf.Deg2Rad), Mathf.Sin(angle * Mathf.Deg2Rad));

            var pImg = CreateImage("Particle", playfield.parent.GetComponent<RectTransform>(), color, Vector2.one * UnityEngine.Random.Range(8, 16));
            pImg.transform.position = worldPos;

            particles.Add(new Particle { rt = pImg.rectTransform, velocity = dir * speed, life = UnityEngine.Random.Range(0.4f, 0.8f), startColor = color, endColor = new Color(color.r, color.g, color.b, 0) });
        }
    }

    void UpdateParticles()
    {
        for (int i = particles.Count - 1; i >= 0; i--)
        {
            var p = particles[i];
            p.life -= Time.unscaledDeltaTime;
            if (p.life <= 0) { if (p.rt != null) Destroy(p.rt.gameObject); particles.RemoveAt(i); continue; }
            p.rt.anchoredPosition += p.velocity * Time.unscaledDeltaTime;
            p.velocity *= 0.98f;
            p.rt.GetComponent<Image>().color = Color.Lerp(p.endColor, p.startColor, p.life / 0.8f);
        }
    }

    IEnumerator ShakeEffect(float duration, float magnitude)
    {
        Vector3 originalPos = playfield.anchoredPosition3D;
        for (float t = 0; t < duration; t += Time.deltaTime)
        {
            float damp = 1 - t / duration;
            playfield.anchoredPosition3D = originalPos + (Vector3)UnityEngine.Random.insideUnitCircle * magnitude * damp;
            yield return null;
        }
        playfield.anchoredPosition3D = originalPos;
    }

    IEnumerator FlashImage(Image image, Color flashColor, float duration) { if (image == null) yield break; Color c = image.color; image.color = flashColor; yield return new WaitForSeconds(duration); if (image != null) image.color = c; }
    IEnumerator AnimateScore(int from, int to) { float d = 0.4f; for (float t = 0; t < d; t += Time.deltaTime) { scoreText.text = $"Счёт: {Mathf.RoundToInt(Mathf.Lerp(from, to, t / d))}"; yield return null; } scoreText.text = $"Счёт: {to}"; }
    delegate float EasingFunction(float t);
    IEnumerator AnimateScale(Transform target, float duration, EasingFunction ease, bool destroyAfter = false) { if (target == null) yield break; target.localScale = Vector3.zero; for (float t = 0; t < duration; t += Time.unscaledDeltaTime) { if (target == null) yield break; target.localScale = Vector3.one * ease(t / duration); yield return null; } if (target != null) target.localScale = destroyAfter ? Vector3.zero : Vector3.one; }
    float EaseOutElastic(float t) { float c4 = (2 * Mathf.PI) / 3; return t == 0 ? 0 : t == 1 ? 1 : Mathf.Pow(2, -10 * t) * Mathf.Sin((t * 10 - 0.75f) * c4) + 1; }
    float EaseInQuad(float t) => t * t;
    #endregion

    #region Утилиты
    void UpdateTopBars(bool forceUpdateScore = false) { if (forceUpdateScore) scoreText.text = $"Счёт: {score}"; bestText.text = $"Рекорд: {bestScore}"; livesText.text = new string('♥', Mathf.Max(0, lives)); }
    void ClearAllItems() { foreach (var item in fallingAnswers) if (item?.rt != null) Destroy(item.rt.gameObject); foreach (var item in fallingBonuses) if (item?.rt != null) Destroy(item.rt.gameObject); fallingAnswers.Clear(); fallingBonuses.Clear(); }
    bool RectOverlap(RectTransform a, RectTransform b) { Rect rA = new Rect(a.position, a.sizeDelta * a.lossyScale.x) { center = a.position }; Rect rB = new Rect(b.position, b.sizeDelta * b.lossyScale.x) { center = b.position }; return rA.Overlaps(rB, true); }
    void Shuffle<T>(IList<T> list) { for (int i = list.Count - 1; i > 0; i--) { int j = rng.Next(i + 1); (list[i], list[j]) = (list[j], list[i]); } }
    Image CreateImage(string name, RectTransform parent, Color color, Vector2 size) { var go = new GameObject(name, typeof(Image)); go.transform.SetParent(parent, false); var i = go.GetComponent<Image>(); i.sprite = whiteSprite; i.type = Image.Type.Sliced; i.color = color; i.rectTransform.sizeDelta = size; return i; }
    Text CreateText(string name, RectTransform parent, int size, FontStyle style, Color color, Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot, Vector2 pos, Vector2 rectSize, bool addOutlineShadow = true, TextAnchor align = TextAnchor.MiddleCenter) { var go = new GameObject(name, typeof(Text)); go.transform.SetParent(parent, false); var t = go.GetComponent<Text>(); try { t.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"); } catch { t.font = Font.CreateDynamicFontFromOSFont("Arial", size); } t.fontSize = size; t.fontStyle = style; t.color = color; t.alignment = align; var rt = t.rectTransform; rt.anchorMin = anchorMin; rt.anchorMax = anchorMax; rt.pivot = pivot; rt.anchoredPosition = pos; rt.sizeDelta = rectSize; if (addOutlineShadow) { go.AddComponent<Outline>().effectColor = new Color(0, 0, 0, 0.6f); go.AddComponent<Shadow>().effectColor = new Color(0, 0, 0, 0.35f); } return t; }
    Button CreateButton(string name, RectTransform parent, string label, Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot, Vector2 pos, Vector2 rectSize, Action onClick) { var rootImg = CreateImage(name, parent, new Color(0.18f, 0.22f, 0.3f), rectSize); var rt = rootImg.rectTransform; rt.anchorMin = anchorMin; rt.anchorMax = anchorMax; rt.pivot = pivot; rt.anchoredPosition = pos; CreateText("Label", rt, 26, FontStyle.Bold, Color.white, Vector2.one * 0.5f, Vector2.one * 0.5f, Vector2.one * 0.5f, Vector2.zero, rectSize).text = label; var btn = rootImg.gameObject.AddComponent<Button>(); btn.onClick.AddListener(() => onClick?.Invoke()); var cb = btn.colors; cb.highlightedColor = new Color(0.22f, 0.26f, 0.36f); cb.pressedColor = new Color(0.16f, 0.2f, 0.28f); btn.colors = cb; return btn; }
    Texture2D MakeVerticalGradientTexture(int w, int h, Color top, Color bottom) { var t = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp }; for (int y = 0; y < h; y++) { var c = Color.Lerp(bottom, top, y / (h - 1f)); for (int x = 0; x < w; x++) t.SetPixel(x, y, c); } t.Apply(); return t; }
    void LoadBest() { bestScore = PlayerPrefs.GetInt("EduCatchQuiz_Best", 0); UpdateTopBars(true); }
    void SaveBest() { PlayerPrefs.SetInt("EduCatchQuiz_Best", bestScore); PlayerPrefs.Save(); }
    #endregion

    #region Банк Вопросов
    void BuildQuestionBank() { questionBank.Clear(); questionBank.Add(new QA { question = "2 + 2 × 3 = ?", answers = new[] { "12", "8", "10" }, correctIndex = 1 }); questionBank.Add(new QA { question = "Корень из 81?", answers = new[] { "9", "8", "7" }, correctIndex = 0 }); questionBank.Add(new QA { question = "Скорость света (в вакууме)", answers = new[] { "3×10^8 м/с", "3×10^6 м/с", "3×10^5 м/с" }, correctIndex = 0 }); questionBank.Add(new QA { question = "H2O — это…", answers = new[] { "Водород", "Вода", "Кислота" }, correctIndex = 1 }); questionBank.Add(new QA { question = "Основной газ в атмосфере Земли", answers = new[] { "Кислород", "Азот", "CO2" }, correctIndex = 1 }); questionBank.Add(new QA { question = "В Unity основной язык скриптов", answers = new[] { "C#", "Java", "Python" }, correctIndex = 0 }); questionBank.Add(new QA { question = "Столица Франции?", answers = new[] { "Берлин", "Париж", "Рим" }, correctIndex = 1 }); questionBank.Add(new QA { question = "Автор «Войны и мира»", answers = new[] { "Достоевский", "Толстой", "Пушкин" }, correctIndex = 1 }); questionBank.Add(new QA { question = "Past Simple от глагола 'go'", answers = new[] { "goed", "gone", "went" }, correctIndex = 2 }); Shuffle(questionBank); }
    #endregion
}