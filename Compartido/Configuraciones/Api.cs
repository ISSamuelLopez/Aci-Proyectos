using RestSharp;

namespace Compartido.Configuraciones
{
    public class Api
    {
        public RestRequest RequestInsertGet(string requestConnekta, Method method, int compania, string conniKey, string conniToken)
        {
            RestRequest request = new RestRequest(requestConnekta, method);
            request.Timeout = TimeSpan.FromHours(1);
            request.AddHeader("IdCompania", compania.ToString());
            request.AddHeader("ConniKey", conniKey);
            request.AddHeader("ConniToken", conniToken);
            request.AddHeader("Content-Type", "application/json; charset=utf-8");

            return request;
        }

        public RestRequest RequestInsertGet(string requestConnekta, string conniKey, string conniToken, Method method)
        {
            RestRequest request = new RestRequest(requestConnekta, method);
            request.Timeout = TimeSpan.FromHours(1);
            request.AddHeader("ConniKey", conniKey);
            request.AddHeader("ConniToken", conniToken);
            request.AddHeader("Content-Type", "application/json; charset=utf-8");

            return request;
        }

        public RestRequest RequestInsertGet(string requestConnekta, string body, Method method, int compania, string conniKey, string conniToken)
        {
            RestRequest request = new RestRequest(requestConnekta, method);
            request.Timeout = TimeSpan.FromHours(1);
            request.AddHeader("IdCompania", compania.ToString());
            request.AddHeader("ConniKey", conniKey);
            request.AddHeader("ConniToken", conniToken);
            request.AddHeader("Content-Type", "application/json; charset=utf-8");
            request.AddParameter("application/json", body, ParameterType.RequestBody);

            return request;
        }

        public RestRequest RequestUpdate(string requestConnekta, string body, int compania, string conniKey, string conniToken)
        {
            RestRequest request = new RestRequest(requestConnekta, Method.Put);
            request.Timeout = TimeSpan.FromHours(1);
            request.AddHeader("IdCompania", compania.ToString());
            request.AddHeader("ConniKey", conniKey);
            request.AddHeader("ConniToken", conniToken);
            request.AddHeader("Content-Type", "application/json; charset=utf-8");
            request.AddParameter("application/json", body, ParameterType.RequestBody);

            return request;
        }

        public RestRequest RequestPost(string requestConnekta, string body, int compania, string conniKey, string conniToken)
        {
            RestRequest request = new RestRequest(requestConnekta, Method.Post);
            request.Timeout = TimeSpan.FromHours(1); 
            request.AddHeader("conniKey", conniKey);
            request.AddHeader("conniToken", conniToken);
            request.AddHeader("Content-Type", "application/json; charset=utf-8");
            request.AddParameter("application/json", body, ParameterType.RequestBody);

            return request;
        }

        public RestRequest GenerarPlano(string requestConnekta, string body, int compania, string conniKey, string conniToken)
        {
            RestRequest request = new RestRequest(requestConnekta, Method.Post);
            request.Timeout = TimeSpan.FromHours(1);
            request.AddHeader("conniKey", conniKey);
            request.AddHeader("conniToken", conniToken);
            request.AddHeader("Content-Type", "application/json; charset=utf-8");
            request.AddParameter("application/json", body, ParameterType.RequestBody);

            return request;
        }
    }
}
