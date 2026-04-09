using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Jobs;
using BenchmarkDotNet.Running;
using MediatR;
using Microsoft.Extensions.DependencyInjection;

// Run the benchmark class when the console app starts.
BenchmarkRunner.Run<UserCreationBenchmark>();

// Use a standard job so the benchmark gathers more stable measurements.
[SimpleJob]
// Capture managed allocations in addition to execution time.
[MemoryDiagnoser]
public class UserCreationBenchmark
{
    // Run enough operations per benchmark method to reduce measurement noise.
    private const int OperationsPerInvoke = 100_000;

    // Reuse a small fixed pool of names instead of creating huge input arrays.
    private const int NamePoolSize = 1_024;

    // Reuse the same in-memory repository for both approaches.
    private readonly UserRepository _repository = new(OperationsPerInvoke);

    // Pre-generate names so the benchmark does not measure random/string setup noise.
    private readonly string[] _names = Enumerable.Range(0, NamePoolSize)
        .Select(index => $"User {index:D4}")
        .ToArray();

    // Hold on to the DI container for the MediatR pipeline.
    private ServiceProvider _serviceProvider = null!;

    // Simulates a controller that calls the service directly.
    private DirectUserController _directController = null!;

    // Simulates a controller that goes through MediatR.
    private CqrsUserController _cqrsController = null!;

    // Build the shared service graph once before benchmarking starts.
    [GlobalSetup]
    public void GlobalSetup()
    {
        // Both benchmark paths must share the exact same service and repository.
        var service = new UserService(_repository);
        _directController = new DirectUserController(service);

        // Set up MediatR with the same service instance used by the direct path.
        var services = new ServiceCollection();
        services.AddSingleton<IUserRepository>(_repository);
        services.AddSingleton(service);
        services.AddMediatR(configuration => configuration.RegisterServicesFromAssemblyContaining<CreateUserHandler>());

        // Resolve the MediatR sender once and keep the controller ready for use.
        _serviceProvider = services.BuildServiceProvider();
        var sender = _serviceProvider.GetRequiredService<ISender>();
        _cqrsController = new CqrsUserController(sender);
    }

    // Reset repository state between benchmark iterations so each run starts equally.
    [IterationSetup]
    public void IterationSetup()
    {
        _repository.Clear();
    }

    // Benchmark the direct Controller -> Service -> Repository flow.
    [Benchmark(Baseline = true, OperationsPerInvoke = OperationsPerInvoke)]
    public async Task<int> DirectServiceCall()
    {
        // Return a checksum so the JIT cannot eliminate the loop body.
        var checksum = 0;

        for (var index = 0; index < OperationsPerInvoke; index++)
        {
            checksum += (await _directController.CreateUserAsync(_names[index % NamePoolSize])).Id;
        }

        return checksum;
    }

    // Benchmark the Controller -> MediatR -> Handler -> Service -> Repository flow.
    [Benchmark(OperationsPerInvoke = OperationsPerInvoke)]
    public async Task<int> MediatRCall()
    {
        // Return a checksum so the JIT cannot eliminate the loop body.
        var checksum = 0;

        for (var index = 0; index < OperationsPerInvoke; index++)
        {
            checksum += (await _cqrsController.CreateUserAsync(_names[index % NamePoolSize])).Id;
        }

        return checksum;
    }

    // Dispose the container when BenchmarkDotNet finishes.
    [GlobalCleanup]
    public void GlobalCleanup()
    {
        _serviceProvider.Dispose();
    }
}

// Simulates a controller that calls the service directly.
public sealed class DirectUserController(UserService service)
{
    // Forward the create request straight to the service using the same async shape as the MediatR path.
    public Task<User> CreateUserAsync(string name) => service.CreateUserAsync(name);
}

// Simulates a controller that dispatches through MediatR.
public sealed class CqrsUserController(ISender sender)
{
    // Send the command through MediatR asynchronously.
    public Task<User> CreateUserAsync(string name) => sender.Send(new CreateUserCommand(name));
}

// Command object used by the MediatR path.
public sealed record CreateUserCommand(string Name) : IRequest<User>;

// MediatR handler that forwards the work to the shared service.
public sealed class CreateUserHandler(UserService service) : IRequestHandler<CreateUserCommand, User>
{
    // Handle the command by calling the same service used in the direct path.
    public Task<User> Handle(CreateUserCommand request, CancellationToken cancellationToken) =>
        service.CreateUserAsync(request.Name);
}

// Application service containing the user creation use case.
public sealed class UserService(IUserRepository repository)
{
    // Create a new user by delegating persistence to the repository asynchronously.
    public Task<User> CreateUserAsync(string name) => repository.AddAsync(name);
}

// Repository abstraction shared by both benchmark paths.
public interface IUserRepository
{
    // Store a new user and return the created entity asynchronously.
    Task<User> AddAsync(string name);
}

// In-memory repository used to avoid database and I/O noise.
public sealed class UserRepository : IUserRepository
{
    // Store created users so the benchmark performs real allocations and inserts.
    private readonly List<User> _users;

    // Generate incremental ids for new users.
    private int _nextId;

    // Pre-size storage to reduce list-resize noise during the benchmark.
    public UserRepository(int capacity)
    {
        _users = new List<User>(capacity);
    }

    // Add a new user to the in-memory collection.
    public Task<User> AddAsync(string name)
    {
        var user = new User(++_nextId, name);
        _users.Add(user);
        return Task.FromResult(user);
    }

    // Reset repository state between benchmark iterations.
    public void Clear()
    {
        _users.Clear();
        _nextId = 0;
    }
}

// Simple entity used by the benchmark scenario.
public sealed record User(int Id, string Name);
