using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Telegram.Bot;
using Telegram.Bot.Args;
using Telegram.Bot.Types.Enums;
using Telegram.Bot.Types.InputFiles;
using Telegram.Bot.Types.ReplyMarkups;

namespace HarryPotterQuizBot
{
    class Program
    {
        private static readonly string Token = "8106072191:AAH1H7e3-d6B6urqOKYAYqetfJyRGVtGykg";

        private static TelegramBotClient _bot;

        //стикеры
        private const string StartStickerUrl =
            "https://tlgrm.ru/_/stickers/a90/399/a9039918-d481-320b-bbae-7b5cc05a520b/256/5.webp";

        private const string FinishStickerUrl =
            "https://tlgrm.ru/_/stickers/a90/399/a9039918-d481-320b-bbae-7b5cc05a520b/256/4.webp";

        private static readonly TimeSpan QuestionTimeLimit = TimeSpan.FromSeconds(30);

        //вопросы квиза
        private static readonly List<Question> Questions = new List<Question>
        {
            new Question
            {
                Text = "1. Кто из персонажей в книгах поттерианы ВПЕРВЫЕ упомянул Хэллоуин?",
                Options = new[]
                {
                    "Гарри Поттер",
                    "Рон Уизли",
                    "Рубеус Хагрид",
                    "Альбус Дамблдор"
                },
                CorrectIndex = 2
            },
            new Question
            {
                Text = "2. Какой дракон достался Гарри Поттеру на Турнире Трех Волшебников?",
                Options = new[]
                {
                    "Венгерская Хвосторога",
                    "Шведский тупорылый",
                    "Валлийский зелёный",
                    "Китайский огненный шар"
                },
                CorrectIndex = 0
            },
            new Question
            {
                Text = "3. Какой патронус у МакГонагалл?",
                Options = new[]
                {
                    "Сова",
                    "Собака",
                    "Кошка",
                    "Кролик"
                },
                CorrectIndex = 2
            },
            new Question
            {
                Text = "4. Какое заклятье нужно, чтобы спастись от дементоров?",
                Options = new[]
                {
                    "Круцио",
                    "Экспекто патронум",
                    "Протего",
                    "Агуаменти"
                },
                CorrectIndex = 1
            },
            new Question
            {
                Text = "5. Как звали хозяина «Дырявого Котла»?",
                Options = new[]
                {
                    "Боб",
                    "Эрл",
                    "Том",
                    "Рон"
                },
                CorrectIndex = 2
            }
        };

        //состояние квиза по каждому пользователю
        private static readonly ConcurrentDictionary<long, QuizState> UserStates =
            new ConcurrentDictionary<long, QuizState>();

        static void Main(string[] args)
        {
            _bot = new TelegramBotClient(Token);

            _bot.OnMessage += Bot_OnMessage;
            _bot.OnCallbackQuery += Bot_OnCallbackQuery;

            _bot.StartReceiving();
            Console.WriteLine("Бот запущен. Нажмите Enter для остановки.");
            Console.ReadLine();
            _bot.StopReceiving();
        }

        private static async void Bot_OnMessage(object sender, MessageEventArgs e)
        {
            if (e.Message == null || e.Message.Type != MessageType.Text)
                return;

            var chatId = e.Message.Chat.Id;
            var text = e.Message.Text.Trim().ToLowerInvariant();

            if (text == "/start")
            {
                await SendStartGreetingAsync(chatId);
                StartQuizForUser(chatId);
                await SendCurrentQuestionAsync(chatId);
            }
            else
            {
                await _bot.SendTextMessageAsync(
                    chatId,
                    "Чтобы начать квиз, отправьте команду /start."
                );
            }
        }

        private static async void Bot_OnCallbackQuery(object sender, CallbackQueryEventArgs e)
        {
            var callback = e.CallbackQuery;
            if (callback.Data == null)
                return;

            var chatId = callback.Message.Chat.Id;
            var userId = callback.From.Id;

            var parts = callback.Data.Split(':');
            if (parts.Length != 2 ||
                !int.TryParse(parts[0], out int questionIndex) ||
                !int.TryParse(parts[1], out int answerIndex))
            {
                await _bot.AnswerCallbackQueryAsync(callback.Id, "Некорректные данные.");
                return;
            }

            var state = UserStates.GetOrAdd(chatId, _ => new QuizState());

            //пользователь отвечает на текущий вопрос
            if (questionIndex != state.CurrentQuestionIndex)
            {
                await _bot.AnswerCallbackQueryAsync(
                    callback.Id,
                    "Этот вопрос уже недействителен."
                );
                return;
            }

            var now = DateTime.UtcNow;
            bool inTime = now - state.LastQuestionTime <= QuestionTimeLimit;

            var question = Questions[questionIndex];

            if (!inTime)
            {
                state.SkippedOrTimeout++;
                await _bot.AnswerCallbackQueryAsync(
                    callback.Id,
                    "Время вышло! Ответ не засчитан."
                );

                await _bot.SendTextMessageAsync(
                    chatId,
                    $"⏰ Время на ответ истекло.\n" +
                    $"Правильный ответ: {question.Options[question.CorrectIndex]}"
                );
            }
            else
            {
                bool isCorrect = answerIndex == question.CorrectIndex;
                if (isCorrect)
                {
                    state.CorrectAnswers++;
                    await _bot.AnswerCallbackQueryAsync(callback.Id, "Верно! ✅");
                    await _bot.SendTextMessageAsync(chatId, "✅ Верно!");
                }
                else
                {
                    state.WrongAnswers++;
                    await _bot.AnswerCallbackQueryAsync(callback.Id, "Неверно ❌");
                    await _bot.SendTextMessageAsync(
                        chatId,
                        "❌ Неверно.\n" +
                        $"Правильный ответ: {question.Options[question.CorrectIndex]}"
                    );
                }
            }

            //переход к следующему вопросу
            state.CurrentQuestionIndex++;

            if (state.CurrentQuestionIndex < Questions.Count)
            {
                await SendCurrentQuestionAsync(chatId);
            }
            else
            {
                await SendQuizResultAsync(chatId, state);
                //сбрасываем состояни чтобы можно было пройти ещё раз
                UserStates.TryRemove(chatId, out _);
            }
        }

        private static async Task SendStartGreetingAsync(long chatId)
        {
            //приветственный стикер
            await _bot.SendStickerAsync(
                chatId,
                new InputOnlineFile(StartStickerUrl)
            );

            string intro =
                "🎩 Добро пожаловать в квиз по миру Гарри Поттера!\n\n" +
                "Вас ждут 5 вопросов.\n" +
                "На каждый вопрос даётся *30 секунд*.\n\n" +
                "Нажмите на вариант ответа под вопросом.\n" +
                "Удачи, маг и волшебник! 🪄";

            await _bot.SendTextMessageAsync(
                chatId,
                intro,
                parseMode: ParseMode.Markdown
            );
        }

        private static void StartQuizForUser(long chatId)
        {
            var state = new QuizState
            {
                CurrentQuestionIndex = 0,
                CorrectAnswers = 0,
                WrongAnswers = 0,
                SkippedOrTimeout = 0,
                LastQuestionTime = DateTime.UtcNow
            };

            UserStates.AddOrUpdate(chatId, state, (key, old) => state);
        }

        private static async Task SendCurrentQuestionAsync(long chatId)
        {
            if (!UserStates.TryGetValue(chatId, out QuizState state))
                return;

            var qIndex = state.CurrentQuestionIndex;
            var question = Questions[qIndex];

            //обновление времени отправки вопроса
            state.LastQuestionTime = DateTime.UtcNow;

            string text =
                $"[ {qIndex + 1} / {Questions.Count} ]\n\n" +
                $"{question.Text}\n\n" +
                $"У вас есть 30 секунд на ответ.";

            //клавиатура
            var keyboard = new InlineKeyboardMarkup(
                question.Options
                    .Select((option, index) =>
                        new[]
                        {
                            new InlineKeyboardButton
                            {
                                Text = option,
                                CallbackData = $"{qIndex}:{index}"
                            }
                        })
                    .ToArray()
            );

            await _bot.SendTextMessageAsync(
                chatId,
                text,
                replyMarkup: keyboard
            );
        }

        private static async Task SendQuizResultAsync(long chatId, QuizState state)
        {
            int total = Questions.Count;
            int correct = state.CorrectAnswers;
            int wrong = state.WrongAnswers;
            int skipped = state.SkippedOrTimeout;

            string resultText =
                "🏁 Тест «Гарри Поттер» завершён!\n\n" +
                $"Вы ответили на {total} вопросов.\n\n" +
                $"✅ Верно  – {correct}\n" +
                $"❌ Неверно – {wrong}\n" +
                $"⏰ Без ответа / время вышло – {skipped}\n\n" +
                "Спасибо за участие! Можете отправить /start, чтобы пройти квиз ещё раз.";

            //результаты
            await _bot.SendTextMessageAsync(chatId, resultText);

            //финальный стикер
            await _bot.SendStickerAsync(
                chatId,
                new InputOnlineFile(FinishStickerUrl)
            );
        }
    }

    class Question
    {
        public string Text { get; set; }
        public string[] Options { get; set; }
        public int CorrectIndex { get; set; }
    }

    class QuizState
    {
        public int CurrentQuestionIndex { get; set; }
        public int CorrectAnswers { get; set; }
        public int WrongAnswers { get; set; }
        public int SkippedOrTimeout { get; set; }
        public DateTime LastQuestionTime { get; set; }
    }
}