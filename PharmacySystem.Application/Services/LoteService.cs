using Mapster;
using PharmacySystem.Application.DTOs;
using PharmacySystem.Application.Interfaces;
using PharmacySystem.Domain.Entities;
using PharmacySystem.Domain.Interfaces;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace PharmacySystem.Application.Services
{
    public class LoteService : ILoteService
    {
        private readonly ILoteRepository _loteRepository;
        private readonly IProductoRepository _productoRepository;
        private readonly ITransaccionKardexRepository _kardexRepository;
        private readonly IInventarioAlmacenCentralRepository _inventarioCentralRepository;
        public LoteService(ILoteRepository loteRepository, IProductoRepository productoRepository, ITransaccionKardexRepository kardexRepository, 
            IInventarioAlmacenCentralRepository inventarioCentralRepository)
        {
            _loteRepository = loteRepository;
            _productoRepository = productoRepository;
            _kardexRepository = kardexRepository;
            _inventarioCentralRepository = inventarioCentralRepository;
        }

        public async Task ActualizarLoteAsync(Guid id, actualizarLoteDto dto)
        {
            var loteExiste = await _loteRepository.ObtenerLotePorIAsync(id);
            if (loteExiste == null)
                throw new KeyNotFoundException("Registro de lote no encontrado.");

            // Determinar valores objetivo para evaluar duplicidad
            var productoIdObjetivo = dto.ProductoId ?? loteExiste.ProductoId;

            if (dto.CodigoLote != null)
            {
                dto.CodigoLote = dto.CodigoLote.Trim().ToUpper();
            }
            var codigoLoteObjetivo = dto.CodigoLote ?? loteExiste.CodigoLote;

            if (await _loteRepository.ExisteCodigoLoteEnOtroRegistroAsync(productoIdObjetivo, codigoLoteObjetivo, id))
            {
                throw new InvalidOperationException(
                    $"El producto ya cuenta con otro lote registrado bajo el código '{codigoLoteObjetivo}'.");
            }

            // Verificar si intentan modificar campos que afectan Inventario / Kardex
            bool cambiaCantidad = dto.CantidadInicialUnidades.HasValue
                && dto.CantidadInicialUnidades.Value != loteExiste.CantidadInicialUnidades;

            bool cambiaCosto = dto.PrecioCostoUnitario.HasValue
                && dto.PrecioCostoUnitario.Value != loteExiste.PrecioCostoUnitario;

            if (cambiaCantidad || cambiaCosto)
            {
                bool tieneMovimientosPosteriores = await _kardexRepository.TieneMovimientosPosterioresAlIngresoAsync(id);
                if (tieneMovimientosPosteriores)
                {
                    throw new InvalidOperationException(
                        "No se puede modificar la cantidad inicial ni el costo porque el lote ya fue derivado a una sede o cuenta con movimientos posteriores en el Kardex.");
                }
            }

            // Guardar referencia del delta de cantidad antes de aplicar dto.Adapt(...)
            int diferenciaCantidad = cambiaCantidad
                ? dto.CantidadInicialUnidades!.Value - loteExiste.CantidadInicialUnidades
                : 0;

            // Actualizar entidad Lote en memoria (ChangeTracker)
            dto.Adapt(loteExiste);

            // Actualizar InventarioAlmacenCentral y TransaccionKardex
            if (cambiaCantidad || cambiaCosto)
            {
                if (cambiaCantidad)
                {
                    var inventarioCentral = await _inventarioCentralRepository.ObtenerPorLoteIdAsync(id);
                    if (inventarioCentral != null)
                    {
                        inventarioCentral.StockFisicoUnidades += diferenciaCantidad;
                        if (inventarioCentral.StockFisicoUnidades < 0)
                            throw new InvalidOperationException("El stock físico en almacén central no puede ser negativo.");

                        inventarioCentral.FechaUltimaActualizacion = DateTime.Now;
                    }
                }

                var movimientoInicial = await _kardexRepository.ObtenerMovimientoInicialPorLoteAsync(id);
                if (movimientoInicial != null)
                {
                    if (cambiaCantidad)
                    {
                        movimientoInicial.CantidadUnidades = dto.CantidadInicialUnidades!.Value;
                        movimientoInicial.StockNuevoUnidades = movimientoInicial.StockAnteriorUnidades + dto.CantidadInicialUnidades!.Value;
                    }

                    if (cambiaCosto)
                    {
                        movimientoInicial.PrecioCostoUnitario = dto.PrecioCostoUnitario!.Value;
                    }
                }
            }

            await _inventarioCentralRepository.GuardarCambiosAsync();
        }

        public async Task<IEnumerable<GetLoteDto>> GetLoteAsync()
        {
            var datosBd = await _loteRepository.ObtenerLotesAsync();

            if (datosBd == null) throw new InvalidOperationException("No existe datos registrado");

            var result = datosBd.Adapt<List<GetLoteDto>>();
            return result;
        }
    }
}
