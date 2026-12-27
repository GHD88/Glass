using System;
using System.Net;
using System.Net.Sockets;

sealed partial class Glass {
    // Only fixed codes leave this helper. Exception messages may contain private URL/proxy details.
    static string NetworkFailureCode(Exception error){
        for(var e=error;e!=null;e=e.InnerException){
            if(e is System.Security.Authentication.AuthenticationException)return "tls";
            var web=e as WebException;
            if(web!=null)switch(web.Status){
                case WebExceptionStatus.TrustFailure:
                case WebExceptionStatus.SecureChannelFailure:return "tls";
                case WebExceptionStatus.NameResolutionFailure:return "dns";
                case WebExceptionStatus.ProxyNameResolutionFailure:return "proxy";
                case WebExceptionStatus.Timeout:return "timeout";
                case WebExceptionStatus.ConnectionClosed:
                case WebExceptionStatus.KeepAliveFailure:return "reset";
            }
            var socket=e as SocketException;
            if(socket!=null){
                if(socket.SocketErrorCode==SocketError.HostNotFound||socket.SocketErrorCode==SocketError.NoData||socket.SocketErrorCode==SocketError.TryAgain)return "dns";
                if(socket.SocketErrorCode==SocketError.TimedOut)return "timeout";
                if(socket.SocketErrorCode==SocketError.ConnectionReset||socket.SocketErrorCode==SocketError.ConnectionAborted)return "reset";
                if(socket.SocketErrorCode==SocketError.ConnectionRefused)return "refused";
                if(socket.SocketErrorCode==SocketError.NetworkUnreachable||socket.SocketErrorCode==SocketError.HostUnreachable)return "route";
            }
        }
        return "connection";
    }
    static string UpdateNetworkMessage(Exception error){
        switch(NetworkFailureCode(error)){
            case "tls":return "Не удалось безопасно проверить сертификат или TLS соединения. Проверьте дату и время Windows и настройки сети. Защита обновления не отключается.";
            case "dns":return "Не удалось определить адрес сервера обновлений (DNS). Проверьте подключение и доступность официального сайта Glass.";
            case "proxy":return "Не удалось разрешить адрес системного прокси. Проверьте настройки подключения Windows.";
            case "timeout":return "Сервер обновлений не ответил вовремя. Повторите попытку или откройте официальный сайт Glass.";
            default:return "Не удалось получить обновление с GitHub или официального сайта Glass. Проверьте подключение или откройте страницу скачивания.";
        }
    }
}
