using System;
using System.Collections.Generic;
using System.Linq;
using SportTrack_Sigdef.Entidades.Entidades;
using SportTrack_Sigdef.Entidades.Enums;

namespace SportTrack_Sigdef.Entidades
{
    public static class VigenciaHelper
    {
        public const int SinVencimiento = 0;
        public const int DesdePago = 1;
        public const int FechaAnual = 2;

        // Argentina mantiene UTC-3 durante todo el año.
        public static DateTime FechaLocal(DateTime utc)
        {
            var value = utc.Kind == DateTimeKind.Local ? utc.ToUniversalTime() : utc;
            return DateTime.SpecifyKind(value.AddHours(-3).Date, DateTimeKind.Utc);
        }

        public static DateTime Hoy => FechaLocal(DateTime.UtcNow);

        public static DocumentacionFederacionPersona? UltimoApto(IEnumerable<DocumentacionFederacionPersona> docs) =>
            docs.Where(d => d.TipoDocumento == (int)TipoDocumentoFederacion.AptoMedico)
                .OrderByDescending(d => d.FechaCarga)
                .ThenByDescending(d => d.Id)
                .FirstOrDefault();

        public static DateTime FinApto(DateTime fechaCarga) => FechaLocal(fechaCarga).AddYears(1);

        public static DateTime? Calcular(Federacion? f, bool esClub, DateTime inicioUtc, DateTime? vencimientoActual = null)
        {
            if (f == null) return null;
            var modo = esClub ? f.VigenciaClubModo : f.VigenciaAtletaModo;
            var inicio = FechaLocal(inicioUtc);

            if (modo == DesdePago)
            {
                var cantidad = esClub ? f.VigenciaClubCantidad : f.VigenciaAtletaCantidad;
                var unidad = esClub ? f.VigenciaClubUnidad : f.VigenciaAtletaUnidad;
                return unidad switch
                {
                    "dias" => inicio.AddDays(cantidad),
                    "anios" => inicio.AddYears(cantidad),
                    _ => inicio.AddMonths(cantidad)
                };
            }

            if (modo == FechaAnual)
            {
                var mes = esClub ? f.VigenciaClubMes : f.VigenciaAtletaMes;
                var dia = esClub ? f.VigenciaClubDia : f.VigenciaAtletaDia;

                DateTime EnAnio(int anio) =>
                    new DateTime(anio, mes, Math.Min(dia, DateTime.DaysInMonth(anio, mes)), 0, 0, 0, DateTimeKind.Utc);

                var fin = EnAnio(inicio.Year);
                if (fin < inicio) fin = EnAnio(inicio.Year + 1);

                // Una renovación anticipada extiende la afiliación al período anual siguiente.
                if (vencimientoActual.HasValue && vencimientoActual.Value.Date >= Hoy && vencimientoActual.Value.Date >= fin.Date)
                    fin = EnAnio(vencimientoActual.Value.Year + 1);

                return fin;
            }

            return null;
        }
    }
}
