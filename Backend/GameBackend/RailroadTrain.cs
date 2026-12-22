/// <summary>
/// The train of today (Railroad.trainTime, Train, TrainCar): the clock's time it is announced at, Train.type, and nine
/// numbers a car from the engine back: carType, frontDecal, red, green, blue, resourceType, loaded, alternateCar and the
/// first of its topFeatures (the only one the original draws).
/// </summary>
public sealed record TrainToday(int Time, int Type, int[] Cars);

/// <summary>What fell off the train while the farmer watched: the car, and the map column it fell on.</summary>
public sealed record TrainDrop(int Car, int X);
public sealed record TrainDropsRequest(Guid RequestId, TrainDrop[]? Drops);

public static partial class GameStateEndpoints
{
    private const int CarNumbers = 9;
    /// <summary>TrainCar.draw: groundLevel is 2592 + 320, a car drops things only between 320 and the map's width less 256.</summary>
    private const int TrainDropRow = 45, FirstTrainDropColumn = 7, LastTrainDropColumn = 67;

    private static void MapTrain(WebApplication app) =>
        app.MapPost("/api/game/train/drops", async (HttpRequest request, TrainDropsRequest input, GameDb db,
            IItemCatalog catalog) => await Change(request, db, input.RequestId, doc => DropFromTrain(doc, input, catalog)));

    /// <summary>Railroad.DayUpdate: one day in five once the railroad is open, between 9:00 and 18:00; null on the others.</summary>
    internal static TrainToday? TrainOf(Guid userId, int day)
    {
        if (day <= EarthquakeDay) return null;
        var random = new Random(StrikeSeed(userId, day, 0));
        if (random.NextDouble() >= 0.2) return null;
        int time = random.Next(900, 1800);
        time -= time % 10;
        // The clock knows no 9:60 to 9:90; there the original's train never comes.
        if (time % 100 >= 60) return null;

        int type = random.NextDouble() < 0.1 ? 3 : random.NextDouble() < 0.1 ? 1 : random.NextDouble() < 0.1 ? 2
            : random.NextDouble() < 0.05 ? 5 : Season(day) == 3 && random.NextDouble() < 0.2 ? 6 : 0;
        int count = random.Next(8, 25);
        if (random.NextDouble() < 0.1) count *= 2;
        var (passenger, coal) = type switch
        {
            0 => (0.2, 0.2), 1 => (0.0, 0.0), 2 => (0.0, 0.7), 3 => (1.0, 0.0), 5 => (0.0, 0.0), _ => (0.0, 1.0)
        };
        (int R, int G, int B) white = (255, 255, 255), dimGray = (105, 105, 105);
        var paint = type switch { 1 => dimGray, 5 => (0, 0, 205), 6 => (255, 0, 0), _ => white };

        var cars = new List<int>(count * CarNumbers);
        void Car(int carType, int decal, (int R, int G, int B) color, int resource, int loaded)
        {
            bool plain = carType == 0 && color != dimGray;
            if (carType is not (0 or 1)) color = white;
            int feature = 0;
            for (int i = 0; plain && i < 6; i++)
            {
                int put = random.NextDouble() >= 0.2 ? -1 : random.Next(2);
                if (i == 0) feature = put;
            }
            bool alternate = carType == 2 && random.NextDouble() < 0.5;
            cars.AddRange([carType, decal, color.R, color.G, color.B, resource, loaded, alternate ? 1 : 0, feature]);
        }

        Car(3, -1, white, 0, 0);
        for (int i = 1; i < count; i++)
        {
            int carType = random.NextDouble() < passenger ? 2 : random.NextDouble() < coal ? 1 : 0;
            var color = paint;
            if (color == white)
            {
                int strong = random.Next(3);
                color = (random.Next(strong == 0 ? 0 : 100, 250), random.Next(strong == 1 ? 0 : 100, 250),
                    random.Next(strong == 2 ? 0 : 100, 250));
            }
            int decal = type == 1 ? 2 : type == 5 ? 1 : type == 6 ? -1 : random.NextDouble() < 0.3 ? random.Next(35) : -1;
            int resource = carType != 1 ? 0 : type == 6 ? 9 : random.Next(9);
            Car(carType, decal, color, resource, random.Next(4, 10));
        }
        return new TrainToday(time, type, cars.ToArray());
    }

    /// <summary>TrainCar.draw: what a car loses, up to what it is loaded with; one in a hundred also loses Leprechaun Shoes.</summary>
    private static string? DropFromTrain(StateDocument doc, TrainDropsRequest input, IItemCatalog catalog)
    {
        const string invalid = "Hàng rơi không hợp lệ.";
        if (input.Drops is not { Length: > 0 and <= 64 }) return invalid;
        if (TrainOf(doc.UserId, doc.GameDay) is not { } train) return "Hôm nay không có tàu.";
        if (!WorldSessionEndpoints.TryGetPlayerTile(doc.UserId, "Railroad", out _, out _)) return "Bạn không ở ga tàu.";
        var progress = doc.Progress;
        if (progress.TrainDropsDay != doc.GameDay || progress.TrainDrops == null)
            (progress.TrainDropsDay, progress.TrainDrops) = (doc.GameDay, new());
        foreach (var drop in input.Drops)
        {
            if (drop == null || drop.Car < 0 || drop.Car >= train.Cars.Length / CarNumbers ||
                drop.X is < FirstTrainDropColumn or > LastTrainDropColumn) return invalid;
            int at = drop.Car * CarNumbers, fallen = progress.TrainDrops.GetValueOrDefault(drop.Car);
            if (train.Cars[at] != 1 || fallen >= train.Cars[at + 6]) continue;
            progress.TrainDrops[drop.Car] = fallen + 1;
            int r = train.Cars[at + 2], g = train.Cars[at + 3], b = train.Cars[at + 4];
            int item = train.Cars[at + 5] switch
            {
                0 => 382,
                1 => r > g ? 378 : g > b ? 380 : b > r ? 384 : 378,
                2 => 388,
                6 => 390,
                7 => Season(doc.GameDay) == 3 ? 536 : doc.GameDay <= 120 || r <= g ? 535 : 537,
                _ => -1
            };
            if (item >= 0 && ResolveObjectId(catalog, item) is string id) Drop(doc, "Railroad", drop.X, TrainDropRow, id, 1);
            if (Random.Shared.NextDouble() < 0.01 && catalog.TryGet("boot_806", out _))
                Drop(doc, "Railroad", drop.X, TrainDropRow, "boot_806", 1);
        }
        return null;
    }
}
