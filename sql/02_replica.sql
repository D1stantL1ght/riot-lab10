IF DB_ID('RIOT_REPLICA') IS NULL
    CREATE DATABASE RIOT_REPLICA;
GO

USE RIOT_REPLICA;
GO

IF OBJECT_ID('Customers', 'U') IS NULL
BEGIN
    CREATE TABLE Customers (
        Id INT IDENTITY(1,1) PRIMARY KEY,
        Name NVARCHAR(100) NOT NULL,
        Phone NVARCHAR(50) NOT NULL,
        Address NVARCHAR(200) NOT NULL
    );
    CREATE TABLE Restaurants (
        Id INT IDENTITY(1,1) PRIMARY KEY,
        Name NVARCHAR(100) NOT NULL,
        Address NVARCHAR(200) NOT NULL
    );
    CREATE TABLE Dishes (
        Id INT IDENTITY(1,1) PRIMARY KEY,
        RestaurantId INT NOT NULL FOREIGN KEY REFERENCES Restaurants(Id),
        Name NVARCHAR(100) NOT NULL,
        Price DECIMAL(10,2) NOT NULL,
        Description NVARCHAR(500) NULL,
        AvailablePortions INT NOT NULL DEFAULT 0
    );
    CREATE TABLE Orders (
        Id INT IDENTITY(1,1) PRIMARY KEY,
        CustomerId INT NOT NULL FOREIGN KEY REFERENCES Customers(Id),
        RestaurantId INT NOT NULL FOREIGN KEY REFERENCES Restaurants(Id),
        TotalAmount DECIMAL(10,2) NOT NULL DEFAULT 0,
        Status NVARCHAR(20) NOT NULL DEFAULT 'Pending',
        CreatedAt DATETIME2 NOT NULL DEFAULT SYSDATETIME(),
        ConfirmedAt DATETIME2 NULL,
        CancelledAt DATETIME2 NULL
    );
    CREATE TABLE OrderDishes (
        OrderId INT NOT NULL FOREIGN KEY REFERENCES Orders(Id),
        DishId INT NOT NULL FOREIGN KEY REFERENCES Dishes(Id),
        PRIMARY KEY (OrderId, DishId)
    );
    CREATE TABLE Deliveries (
        Id INT IDENTITY(1,1) PRIMARY KEY,
        OrderId INT NOT NULL FOREIGN KEY REFERENCES Orders(Id),
        DeliveryPerson NVARCHAR(100) NOT NULL,
        Status NVARCHAR(20) NOT NULL DEFAULT 'Assigned',
        AssignedAt DATETIME2 NOT NULL DEFAULT SYSDATETIME()
    );
END
GO

IF NOT EXISTS (SELECT 1 FROM Customers)
BEGIN
    SET IDENTITY_INSERT Customers ON;
    INSERT INTO Customers (Id, Name, Phone, Address) VALUES
        (1, N'Габбро', N'+4', N'Пучина гиганта'),
        (2, N'Шпат', N'+5', N'Черный терновик');
    SET IDENTITY_INSERT Customers OFF;
END
GO

IF NOT EXISTS (SELECT 1 FROM Restaurants)
BEGIN
    SET IDENTITY_INSERT Restaurants ON;
    INSERT INTO Restaurants (Id, Name, Address) VALUES
        (1, N'Whiring in Rags', N'Ревашоль'),
        (2, N'Random Play', N'Шестая улица');
    SET IDENTITY_INSERT Restaurants OFF;
END
GO

IF NOT EXISTS (SELECT 1 FROM Dishes)
BEGIN
    SET IDENTITY_INSERT Dishes ON;
    INSERT INTO Dishes (Id, RestaurantId, Name, Price, Description, AvailablePortions) VALUES
        (1, 1, N'Красный командор', 450.00, N'...', 5),
        (2, 1, N'Хмельное нечто', 550.00, N'...', 5),
        (3, 1, N'Ещё один красный командор', 600.00, N'...', 5),
        (4, 2, N'Калифорния', 650.00, N'Ролл с крабом', 1),
        (5, 2, N'Филадельфия', 750.00, N'Ролл с лососем', 1),
        (6, 2, N'Унаги', 700.00, N'Ролл с угрем', 1);
    SET IDENTITY_INSERT Dishes OFF;
END
GO