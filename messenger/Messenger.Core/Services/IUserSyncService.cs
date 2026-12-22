namespace Messenger.Core.Services;

// Сервис для синхронизации пользователей между Identity и нашей моделью
public interface IUserSyncService
{
    
       //Синхронизирует пользователя из Identity с нашей моделью.
       //Если пользователя нет в нашей БД — создаёт.
    //<param name="identityUserId">ID пользователя из AspNetUsers</param>
    //<param name="email">Email пользователя</param>
    //<param name="name">Имя пользователя</param>
    //<param name="provider">Провайдер (Google, Local, etc.)</param>
    //<returns>ID пользователя в нашей модели</returns> 
    Task<Guid> SyncUserAsync(string identityUserId, string email, string name, string provider);
}