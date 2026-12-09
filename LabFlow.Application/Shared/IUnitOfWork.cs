namespace LabFlow.Application.Shared;

/// <summary>
/// Saves all tracked changes of one operation. One operation = one <see cref="SaveChanges"/>,
/// except inside <see cref="InTransaction"/>. Throws only Application exceptions
/// (<see cref="Exceptions.ConcurrencyException"/>, <see cref="Exceptions.ConflictException"/>).
/// </summary>
public interface IUnitOfWork
{
    Task SaveChanges();

    Task InTransaction(Func<Task> action);
}
