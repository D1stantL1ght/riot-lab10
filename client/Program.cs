using System;
using System.Text.Json;

namespace DistributedSystem.Client
{
    class Program
    {
        static Client client;
        static RequestBuilder builder;

        static TimeSpan _timeOffset = TimeSpan.Zero;
        static bool _timeSynced = false;

        static void Main(string[] args)
        {
            Console.Title = "Клиент доставки еды";
            Console.OutputEncoding = System.Text.Encoding.UTF8;

            TimeSpan clockOffset = TimeSpan.Zero;
            if (args.Length > 0 && int.TryParse(args[0], out int offsetSeconds))
                clockOffset = TimeSpan.FromSeconds(offsetSeconds);

            Console.WriteLine("Клиент");
            Console.WriteLine($"Смещение часов: {clockOffset.TotalSeconds:+0;-0;0} сек");
            Console.WriteLine();

            string serverHost = Environment.GetEnvironmentVariable("SERVER_HOST") ?? "127.0.0.1";
            int serverPort = int.TryParse(Environment.GetEnvironmentVariable("SERVER_PORT"), out var p) ? p : 8888;
            client = new Client(serverHost, serverPort, clockOffset); builder = new RequestBuilder();

            if (!client.Connect())
            {
                Console.WriteLine("Сервер недоступен!");
                Console.ReadKey();
                return;
            }

            Console.WriteLine("Подключен к серверу\n");

            while (true)
            {
                Console.WriteLine("1.  Создать заказ");
                Console.WriteLine("2.  Добавить блюдо");
                Console.WriteLine("3.  Отменить заказ");
                Console.WriteLine("4.  Назначить доставку");
                Console.WriteLine("5.  Информация о заказе");
                Console.WriteLine("6.  Все заказы");
                Console.WriteLine("7.  Заказать блюдо");
                Console.WriteLine("8.  Показать локальное время клиента");
                Console.WriteLine("9.  Запросить время сервера");
                Console.WriteLine("10. Синхронизировать время (с RTT)");
                Console.WriteLine("11. Показать скорректированное время");
                Console.WriteLine("12. Показать RTT");
                Console.WriteLine("13. Состояние Primary / Replica");
                Console.WriteLine("14. Сравнить Primary и Replica");
                Console.WriteLine("15. Смоделировать отказ Primary");
                Console.WriteLine("16. Восстановить Primary (Recovery)");
                Console.WriteLine("17. Синхронизировать Primary <- Replica");
                Console.WriteLine("18. Показать журнал событий");
                Console.WriteLine("20. Список подписчиков и очередей");
                Console.WriteLine("21. Отключить/включить подписчика");
                Console.WriteLine("22. Повторить доставку из очереди");
                Console.WriteLine("23. Статистика Analytics");
                Console.WriteLine("24. Ручная публикация события");
                Console.WriteLine("25. Состояние кластера");
                Console.WriteLine("26. Выбрать лидера");
                Console.WriteLine("27. Смоделировать отказ узла");
                Console.WriteLine("28. Восстановить узел");
                Console.WriteLine("29. Heartbeat (проверка + переизбрание)");
                Console.WriteLine("30. Предложить значение и голосовать");
                Console.WriteLine("0.  Выход");
                Console.Write("> ");

                string choice = Console.ReadLine();
                Console.WriteLine();

                switch (choice)
                {
                    case "1": CreateOrder(); break;
                    case "2": AddDish(); break;
                    case "3": CancelOrder(); break;
                    case "4": AssignDelivery(); break;
                    case "5": GetOrder(); break;
                    case "6": GetAllOrders(); break;
                    case "7": BookDish(); break;
                    case "8": ShowLocalTime(); break;
                    case "9": RequestServerTime(); break;
                    case "10": SyncTime(); break;
                    case "11": ShowCorrectedTime(); break;
                    case "12": ShowRtt(); break;
                    case "13": ShowNodeState(); break;
                    case "14": CompareNodes(); break;
                    case "15": SimulatePrimaryFailure(); break;
                    case "16": RestorePrimary(); break;
                    case "17": SyncNodes(); break;
                    case "18": ShowEvents(); break;
                    case "20": ShowSubscribers(); break;
                    case "21": SetSubscriberState(); break;
                    case "22": FlushRetries(); break;
                    case "23": ShowAnalytics(); break;
                    case "24": ManualPublish(); break;
                    case "25": ClusterState(); break;
                    case "26": ElectLeader(); break;
                    case "27": FailNode(); break;
                    case "28": RestoreNode(); break;
                    case "29": Heartbeat(); break;
                    case "30": Propose(); break;
                    case "0":
                        client.Disconnect();
                        return;
                    default:
                        Console.WriteLine("Неверный выбор");
                        break;
                }

                Console.WriteLine("\nНажмите Enter...");
                Console.ReadLine();
                Console.Clear();
            }
        }

        static void CreateOrder()
        {
            try
            {
                Console.Write("ID клиента: ");
                int customerId = int.Parse(Console.ReadLine());
                Console.Write("ID ресторана: ");
                int restaurantId = int.Parse(Console.ReadLine());
                Console.Write("ID блюд (через запятую): ");
                string[] ids = Console.ReadLine().Split(',');
                int[] dishIds = Array.ConvertAll(ids, int.Parse);

                string json = builder.CreateOrder(customerId, restaurantId, dishIds);
                PrintResponse(client.Send(json));
            }
            catch (Exception ex) { Console.WriteLine($"Ошибка: {ex.Message}"); }
        }

        static void AddDish()
        {
            try
            {
                Console.Write("ID заказа: "); int orderId = int.Parse(Console.ReadLine());
                Console.Write("ID блюда: "); int dishId = int.Parse(Console.ReadLine());
                PrintResponse(client.Send(builder.AddDish(orderId, dishId)));
            }
            catch (Exception ex) { Console.WriteLine($"Ошибка: {ex.Message}"); }
        }

        static void CancelOrder()
        {
            try
            {
                Console.Write("ID заказа: "); int orderId = int.Parse(Console.ReadLine());
                PrintResponse(client.Send(builder.CancelOrder(orderId)));
            }
            catch (Exception ex) { Console.WriteLine($"Ошибка: {ex.Message}"); }
        }

        static void AssignDelivery()
        {
            try
            {
                Console.Write("ID заказа: "); int orderId = int.Parse(Console.ReadLine());
                Console.Write("Имя курьера: "); string courier = Console.ReadLine();
                PrintResponse(client.Send(builder.AssignDelivery(orderId, courier)));
            }
            catch (Exception ex) { Console.WriteLine($"Ошибка: {ex.Message}"); }
        }

        static void GetOrder()
        {
            try
            {
                Console.Write("ID заказа: "); int orderId = int.Parse(Console.ReadLine());
                PrintResponse(client.Send(builder.GetOrder(orderId)));
            }
            catch (Exception ex) { Console.WriteLine($"Ошибка: {ex.Message}"); }
        }

        static void GetAllOrders()
        {
            PrintResponse(client.Send(builder.GetAllOrders()));
        }

        static void BookDish()
        {
            try
            {
                Console.Write("ID ресторана: "); int restaurantId = int.Parse(Console.ReadLine());
                Console.Write("ID блюда: "); int dishId = int.Parse(Console.ReadLine());

                ShowDishState(restaurantId, dishId, "ДО брони");

                string json = builder.BookDish(restaurantId, dishId);
                var start = DateTime.Now;
                string response = client.Send(json);
                var elapsed = (DateTime.Now - start).TotalMilliseconds;

                PrintResponse(response);
                Console.WriteLine($"\nВремя обработки: {elapsed:F0} ms");

                try
                {
                    using var doc = JsonDocument.Parse(response);
                    var root = doc.RootElement;
                    if (root.TryGetProperty("data", out var data) &&
                        data.TryGetProperty("Remaining", out var rem))
                        Console.WriteLine($"\n[РЕСУРС] Остаток порций после брони: {rem.GetInt32()}");
                    else if (root.TryGetProperty("success", out var s) && !s.GetBoolean())
                        Console.WriteLine("\n[РЕСУРС] Бронь не выполнена — состояние не изменилось");
                }
                catch { }
            }
            catch (Exception ex) { Console.WriteLine($"Ошибка: {ex.Message}"); }
        }

        static void ShowDishState(int restaurantId, int dishId, string label)
        {
            try
            {
                string response = client.Send(builder.GetDish(restaurantId, dishId));
                using var doc = JsonDocument.Parse(response);
                var root = doc.RootElement;

                if (root.GetProperty("success").GetBoolean())
                {
                    var data = root.GetProperty("data");
                    Console.WriteLine($"[РЕСУРС] {label}: «{data.GetProperty("Name").GetString()}» — доступно порций: {data.GetProperty("AvailablePortions").GetInt32()}");
                }
                else
                {
                    Console.WriteLine($"[РЕСУРС] {label}: {root.GetProperty("message").GetString()}");
                }
            }
            catch (Exception ex) { Console.WriteLine($"[РЕСУРС] Не удалось получить состояние: {ex.Message}"); }
        }

        static void ShowLocalTime()
        {
            DateTime local = client.GetLocalTime();
            DateTime utc = DateTime.UtcNow;

            Console.WriteLine("Локальное время клиента:");
            Console.WriteLine($"Локальное время (UTC + offset): {local:HH:mm:ss.fff}");
            Console.WriteLine($"Системное UTC:                  {utc:HH:mm:ss.fff}");
            Console.WriteLine($"Смещение часов клиента:         {client.ClockOffset.TotalSeconds:+0;-0;0} сек");

            if (_timeSynced)
            {
                Console.WriteLine();
                Console.WriteLine($"Синхронизировано: да");
                Console.WriteLine($"Поправка:         {_timeOffset.TotalSeconds:+0.000;-0.000;0.000} сек");
                Console.WriteLine($"Скорректированное:{(local + _timeOffset):HH:mm:ss.fff}");
            }
            else
            {
                Console.WriteLine();
                Console.WriteLine("Время не синхронизировано. Выполните пункт 10.");
            }
        }

        static void RequestServerTime()
        {
            try
            {
                Console.WriteLine("Запрос времени сервера (без синхронизации)...");
                DateTime clientLocal = client.GetLocalTime();
                Console.WriteLine($"Локальное время клиента: {clientLocal:HH:mm:ss.fff}");

                string response = client.Send(builder.GetTime());
                using var doc = JsonDocument.Parse(response);
                var root = doc.RootElement;

                if (!root.GetProperty("success").GetBoolean())
                {
                    Console.WriteLine($"Ошибка: {root.GetProperty("message").GetString()}");
                    return;
                }

                var serverTime = DateTimeOffset.Parse(
                    root.GetProperty("data").GetProperty("ServerTime").GetString()).UtcDateTime;
                var diff = clientLocal - serverTime;

                Console.WriteLine($"Время сервера:           {serverTime:HH:mm:ss.fff}");
                Console.WriteLine($"Разница (Client-Server): {diff.TotalSeconds:+0.000;-0.000;0.000} сек");
            }
            catch (Exception ex) { Console.WriteLine($"Ошибка: {ex.Message}"); }
        }

        static void SyncTime()
        {
            try
            {
                Console.WriteLine("Синхронизируем время...\n");
                Console.Write("Задержка сервера (мс, 0 = без задержки): ");
                if (!int.TryParse(Console.ReadLine(), out int delayMs)) delayMs = 0;
                Console.WriteLine();

                DateTime requestTime = DateTime.UtcNow;
                DateTime clientLocalBefore = requestTime + client.ClockOffset;
                Console.WriteLine($"[ДО] Локальное время клиента: {clientLocalBefore:HH:mm:ss.fff}");

                string response = client.Send(builder.GetTime(delayMs));
                DateTime responseTime = DateTime.UtcNow;

                using var doc = JsonDocument.Parse(response);
                var root = doc.RootElement;

                if (!root.GetProperty("success").GetBoolean())
                {
                    Console.WriteLine($"Ошибка: {root.GetProperty("message").GetString()}");
                    return;
                }

                var serverTime = DateTimeOffset.Parse(
                    root.GetProperty("data").GetProperty("ServerTime").GetString()).UtcDateTime;

                TimeSpan rtt = responseTime - requestTime;
                TimeSpan networkDelay = TimeSpan.FromMilliseconds(rtt.TotalMilliseconds / 2);
                DateTime estimatedServerAtClient = serverTime + networkDelay;
                TimeSpan offset = estimatedServerAtClient - clientLocalBefore;

                _timeOffset = offset;
                _timeSynced = true;

                DateTime correctedTime = clientLocalBefore + offset;

                Console.WriteLine($"[СЕРВЕР] Server time:              {serverTime:HH:mm:ss.fff}");
                Console.WriteLine($"[СЕТЬ]   Request time (UTC):        {requestTime:HH:mm:ss.fff}");
                Console.WriteLine($"[СЕТЬ]   Response time (UTC):       {responseTime:HH:mm:ss.fff}");
                Console.WriteLine($"[СЕТЬ]   RTT:                       {rtt.TotalMilliseconds:F1} ms");
                Console.WriteLine($"[СЕТЬ]   Network delay (RTT/2):     {networkDelay.TotalMilliseconds:F1} ms");
                Console.WriteLine();
                Console.WriteLine($"[РАСЧЁТ] Offset = Server - Client:  {offset.TotalSeconds:+0.000;-0.000;0.000} сек");
                Console.WriteLine($"[РАСЧЁТ] Corrected time:            {correctedTime:HH:mm:ss.fff}");
                Console.WriteLine($"[РАСЧЁТ] Разница после синхр.:      {(correctedTime - serverTime).TotalMilliseconds:F1} ms");
            }
            catch (Exception ex) { Console.WriteLine($"Ошибка: {ex.Message}"); }
        }

        static void ShowCorrectedTime()
        {
            if (!_timeSynced)
            {
                Console.WriteLine("Время не синхронизировано. Сначала выполните пункт 10.");
                return;
            }

            DateTime local = client.GetLocalTime();
            DateTime corrected = local + _timeOffset;

            Console.WriteLine("Скорректированное время");
            Console.WriteLine($"Локальное время клиента:  {local:HH:mm:ss.fff}");
            Console.WriteLine($"Поправка:                 {_timeOffset.TotalSeconds:+0.000;-0.000;0.000} сек");
            Console.WriteLine($"Скорректированное время:  {corrected:HH:mm:ss.fff}");
        }

        static void ShowRtt()
        {
            try
            {
                Console.WriteLine("Измерение RTT");
                DateTime requestTime = DateTime.UtcNow;
                client.Send(builder.GetTime());
                DateTime responseTime = DateTime.UtcNow;
                TimeSpan rtt = responseTime - requestTime;

                Console.WriteLine($"Request time:  {requestTime:HH:mm:ss.fff}");
                Console.WriteLine($"Response time: {responseTime:HH:mm:ss.fff}");
                Console.WriteLine($"RTT:           {rtt.TotalMilliseconds:F1} ms");
                Console.WriteLine($"Network delay: {rtt.TotalMilliseconds / 2:F1} ms");
            }
            catch (Exception ex) { Console.WriteLine($"Ошибка: {ex.Message}"); }
        }

        static void ShowNodeState()
        {
            PrintResponse(client.Send(builder.GetNodeState()));
        }

        static void CompareNodes()
        {
            PrintResponse(client.Send(builder.Compare()));
        }

        static void SimulatePrimaryFailure()
        {
            Console.Write("Сделать Primary недоступным? (y/n): ");
            bool on = Console.ReadLine()?.Trim().ToLower() == "y";
            PrintResponse(client.Send(builder.SimulateFailure("Primary", on)));
        }

        static void RestorePrimary()
        {
            PrintResponse(client.Send(builder.RestorePrimary()));
        }

        static void SyncNodes()
        {
            PrintResponse(client.Send(builder.Sync()));
        }

        static void ShowEvents()
        {
            PrintResponse(client.Send(builder.GetAllEvents()));
        }

        static void ShowSubscribers()
        {
            PrintResponse(client.Send(builder.GetSubscribers()));
        }

        static void SetSubscriberState()
        {
            string[] names = { "Logger", "StockService", "DeliveryService", "AnalyticsService" };

            Console.WriteLine("Подписчики:");
            for (int i = 0; i < names.Length; i++)
                Console.WriteLine($"  {i + 1}. {names[i]}");
            Console.WriteLine("  0. Отмена");

            Console.Write("Выберите номер подписчика: ");
            string input = Console.ReadLine()?.Trim();

            if (!int.TryParse(input, out int idx) || idx == 0 || idx < 1 || idx > names.Length)
            {
                Console.WriteLine("Отменено.");
                return;
            }

            string name = names[idx - 1];

            bool state;
            while (true)
            {
                Console.Write($"Состояние для {name} (0 = выключен, 1 = включён): ");
                string stateInput = Console.ReadLine()?.Trim();
                if (stateInput == "0") { state = false; break; }
                if (stateInput == "1") { state = true; break; }
                Console.WriteLine("Введите 0 или 1");
            }

            PrintResponse(client.Send(builder.SetSubscriberState(name, state)));
        }

        static void FlushRetries()
        {
            PrintResponse(client.Send(builder.FlushRetries()));
        }

        static void ShowAnalytics()
        {
            PrintResponse(client.Send(builder.GetAnalytics()));
        }

        static void ManualPublish()
        {
            Console.Write("Тип события (OrderCreated/OrderCancelled/DeliveryAssigned): ");
            string type = Console.ReadLine();
            Console.Write("EntityId (ID заказа): ");
            int id = int.Parse(Console.ReadLine());
            PrintResponse(client.Send(builder.PublishEvent(type, id)));
        }

        static void PrintResponse(string json)
        {
            try
            {
                using var doc = JsonDocument.Parse(json);
                var root = doc.RootElement;

                if (root.TryGetProperty("success", out var success))
                {
                    Console.WriteLine(root.TryGetProperty("message", out var m) ? m.GetString() : "");
                    if (!success.GetBoolean()) return;
                }

                if (root.TryGetProperty("data", out var data))
                {
                    Console.WriteLine("\nДанные:");
                    PrintFormattedData(data, 0);
                }
            }
            catch
            {
                Console.WriteLine(json);
            }
        }

        static void PrintFormattedData(JsonElement element, int indent)
        {
            string indentStr = new string(' ', indent * 2);

            switch (element.ValueKind)
            {
                case JsonValueKind.Object:
                    foreach (var prop in element.EnumerateObject())
                    {
                        if (prop.Value.ValueKind == JsonValueKind.Array ||
                            prop.Value.ValueKind == JsonValueKind.Object)
                        {
                            Console.WriteLine($"{indentStr}| {prop.Name}:");
                            PrintFormattedData(prop.Value, indent + 1);
                        }
                        else
                        {
                            string value = prop.Value.ToString();
                            if (prop.Name == "Price" || prop.Name == "TotalAmount")
                                value = $"{decimal.Parse(value)} $";
                            else if (prop.Name == "CreatedAt" || prop.Name == "ConfirmedAt" ||
                                     prop.Name == "CancelledAt" || prop.Name == "AssignedAt" ||
                                     prop.Name == "Timestamp")
                                value = (string.IsNullOrEmpty(value) || value == "null")
                                    ? "—"
                                    : DateTime.Parse(value).ToString("dd.MM.yyyy HH:mm:ss");
                            Console.WriteLine($"{indentStr}  {prop.Name}: {value}");
                        }
                    }
                    break;

                case JsonValueKind.Array:
                    int index = 1;
                    foreach (var item in element.EnumerateArray())
                    {
                        if (item.ValueKind == JsonValueKind.Object)
                        {
                            if (item.TryGetProperty("Name", out var nameProp))
                            {
                                Console.WriteLine($"{indentStr}  {index}. {nameProp.GetString()}");
                                foreach (var prop in item.EnumerateObject())
                                {
                                    if (prop.Name == "Name" || prop.Name == "Id") continue;
                                    string value = prop.Value.ToString();
                                    if (prop.Name == "Price") value = $"{decimal.Parse(value)}$";
                                    Console.WriteLine($"{indentStr}     {prop.Name}: {value}");
                                }
                            }
                            else
                            {
                                Console.WriteLine($"{indentStr}  [{index}]");
                                PrintFormattedData(item, indent + 1);
                            }
                        }
                        else Console.WriteLine($"{indentStr}  {index}. {item}");
                        index++;
                    }
                    break;

                default:
                    Console.WriteLine($"{indentStr}{element}");
                    break;
            }
        }
        static void ClusterState()
        {
            PrintResponse(client.Send(builder.ClusterState()));
        }

        static void ElectLeader()
        {
            PrintResponse(client.Send(builder.ElectLeader()));
        }

        static void FailNode()
        {
            Console.Write("ID узла для отказа (1..5): ");
            int id = int.Parse(Console.ReadLine());
            PrintResponse(client.Send(builder.FailNode(id)));
        }

        static void RestoreNode()
        {
            Console.Write("ID узла для восстановления (1..5): ");
            int id = int.Parse(Console.ReadLine());
            PrintResponse(client.Send(builder.RestoreNode(id)));
        }

        static void Heartbeat()
        {
            PrintResponse(client.Send(builder.Heartbeat()));
        }

        static void Propose()
        {
            Console.Write("Предлагаемое значение: ");
            string value = Console.ReadLine();
            Console.Write("Все доступные голосуют YES? (y/n): ");
            bool yes = Console.ReadLine()?.Trim().ToLower() == "y";
            PrintResponse(client.Send(builder.Propose(value, yes)));
        }
    }
}