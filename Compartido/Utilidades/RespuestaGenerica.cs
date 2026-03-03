namespace Compartido.Utilidades
{
    public class RespuestaGenerica
    {
        // ✅ Respuesta Exitosa
        public Generica<object> Exitosa() =>
            new Generica<object> { codigo = 0, mensaje = "Transacción Exitosa", detalle = "Consulte el log de transacciones de connekta para conocer el detalle la peticion realizada" };

        public Generica<object> Exitosa(dynamic detalle) =>
            new Generica<object> { codigo = 0, mensaje = "Transacción Exitosa", detalle = detalle };

        public Generica<object> Exitosa(dynamic mensaje, dynamic detalle = null) =>
            new Generica<object> { codigo = 0, mensaje = mensaje, detalle = detalle };

        // ❌ Error General
        public Generica<object> Error() =>
            new Generica<object> { codigo = 1, mensaje = "Error", detalle = "Consulte el log de transacciones de connekta para conocer el detalle la peticion realizada" };

        public Generica<object> Error(dynamic detalle) =>
            new Generica<object> { codigo = 1, mensaje = "Error", detalle = detalle };

        public Generica<object> Error(int codigo, string mensaje, dynamic? detalle = null) =>
            new Generica<object> { codigo = codigo, mensaje = mensaje, detalle = detalle };

        // 🧨 Excepción
        public Generica<object> Excepcion() =>
            new Generica<object> { codigo = 10, mensaje = "Excepción", detalle = "Consulte el log de transacciones de connekta para conocer el detalle la peticion realizada" };

        public Generica<object> Excepcion(dynamic detalle) =>
            new Generica<object> { codigo = 10, mensaje = "Excepción", detalle = detalle };

        public Generica<object> Excepcion(int codigo, string mensaje, dynamic? detalle = null) =>
            new Generica<object> { codigo = codigo, mensaje = mensaje, detalle = detalle };

        public const string MsjNoAutorizado = "No autorizado";
    }

    public class Generica<T>
    {
        public int codigo { get; set; }
        public string mensaje { get; set; }
        public T detalle { get; set; }
    }
}
