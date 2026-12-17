using Microsoft.EntityFrameworkCore;
using PharmacySystem.Domain.Entities;
using PharmacySystem.Domain.Interfaces;
using PharmacySystem.Infrastructure.Data;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace PharmacySystem.Infrastructure.Repositories
{
    public class LoteRepository : ILoteRepository
    {
        private readonly ApplicationDbContext _context;
        public LoteRepository(ApplicationDbContext context)
        {
            _context = context;
        }

        public async Task ActualizarloteAsync(Lote lote)
        {
            await _context.SaveChangesAsync();
        }

        public async Task CrearLoteAsync(Lote lote)
        {
            await _context.Lotes.AddAsync(lote);
        }

        public async Task<bool> ExisteCodigoLoteEnOtroRegistroAsync(Guid productoId, string codigoLote, Guid loteIdActual)
        {
            return await _context.Lotes
                .AnyAsync(l => l.ProductoId == productoId
                            && l.CodigoLote == codigoLote
                            && l.Id != loteIdActual);
        }

        public async Task<bool> ExisteLoteEnProductoAsync(Guid productoId, string codigoLote)
        {
            return await _context.Lotes.AnyAsync(l => l.ProductoId == productoId && l.CodigoLote.ToLower() == codigoLote.ToLower());
        }

        public async Task<Lote?> ObtenerLotePorIAsync(Guid id)
        {
            return await _context.Lotes.FirstOrDefaultAsync(l => l.Id == id);
        }

        public async Task<IEnumerable<Lote>> ObtenerLotesAsync()
        {
            return await _context.Lotes
                .AsNoTracking()
                .Include(l => l.Producto)
                .ToListAsync();
        }

        public async Task<bool> TieneDerivacionesASedesAsync(Guid id)
        {
            return await _context.InventarioSedes
                .AnyAsync(i => i.LoteId == id);
        }
    }
}
