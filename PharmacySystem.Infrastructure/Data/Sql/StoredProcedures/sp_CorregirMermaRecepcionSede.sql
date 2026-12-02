USE [PharmacyDb]
GO

/****** Object:  StoredProcedure [dbo].[sp_CorregirMermaRecepcionSede]    Script Date: 2/12/2026 10:07:05 ******/
SET ANSI_NULLS ON
GO

SET QUOTED_IDENTIFIER ON
GO

                CREATE   PROCEDURE [dbo].[sp_CorregirMermaRecepcionSede]
                    @InventarioSedeId UNIQUEIDENTIFIER,
                    @SedeUsuarioId UNIQUEIDENTIFIER,
                    @UsuarioId UNIQUEIDENTIFIER,
                    @NuevaCantidadDanada INT,
                    @MotivoCorreccion NVARCHAR(500) = NULL,
                    @EstadoActivo INT,
                    @EstadoAgotado INT,
                    @TipoMovimientoAjuste INT,
                    @FechaActual DATETIME2
                AS
                BEGIN
                    SET NOCOUNT ON;
                    SET XACT_ABORT ON;
                    IF @NuevaCantidadDanada < 0
                        THROW 51030, 'La cantidad dañada no puede ser un número negativo.', 1;
                    BEGIN TRANSACTION;
                    DECLARE @SedeRegistroId UNIQUEIDENTIFIER;
                    DECLARE @LoteId UNIQUEIDENTIFIER;
                    DECLARE @StockAnterior INT;
                    DECLARE @UltimaDanada INT;
                    DECLARE @DanadaAcumulada INT;
                    DECLARE @EstadoActual INT;
                    DECLARE @PrecioCostoUnitario DECIMAL(18,2);
                    SELECT 
                        @SedeRegistroId = i.SedeId,
                        @LoteId = i.LoteId,
                        @StockAnterior = i.StockFisicoUnidades,
                        @UltimaDanada = i.UltimaCantidadDaniada,
                        @DanadaAcumulada = i.CantidadDaniadaAcumulada,
                        @EstadoActual = i.Estado,
                        @PrecioCostoUnitario = l.PrecioCostoUnitario
                    FROM InventarioSedes i WITH (UPDLOCK, ROWLOCK)
                    INNER JOIN Lotes l ON i.LoteId = l.Id
                    WHERE i.Id = @InventarioSedeId;
                    IF @SedeRegistroId IS NULL
                        THROW 51031, 'El registro de inventario no fue encontrado.', 1;
                    IF @SedeRegistroId <> @SedeUsuarioId
                        THROW 51032, 'No tiene permisos para modificar inventarios de otra sede.', 1;
                    IF @EstadoActual <> @EstadoActivo AND @EstadoActual <> @EstadoAgotado
                        THROW 51033, 'Solo se pueden corregir mermas de registros recepcionados.', 1;
                    DECLARE @DiferenciaStock INT = @UltimaDanada - @NuevaCantidadDanada;
                    DECLARE @StockNuevo INT = @StockAnterior + @DiferenciaStock;
                    DECLARE @NuevaDanadaAcumulada INT = @DanadaAcumulada - @DiferenciaStock;
                    IF @StockNuevo < 0
                    BEGIN
                        DECLARE @MsgStock NVARCHAR(300) = CONCAT('No se puede ajustar la merma. El stock vendible actual (', @StockAnterior, ') es menor a la reducción solicitada.');
                        THROW 51034, @MsgStock, 1;
                    END
                    IF @NuevaDanadaAcumulada < 0
                        THROW 51035, 'El ajuste dejaría el acumulado total de mermas en un número negativo.', 1;
                    DECLARE @NuevoEstado INT = CASE WHEN @StockNuevo > 0 THEN @EstadoActivo ELSE @EstadoAgotado END;
                    DECLARE @NuevaObs NVARCHAR(500) = CASE 
                        WHEN NULLIF(LTRIM(RTRIM(@MotivoCorreccion)), '') IS NOT NULL THEN CONCAT('[CORREGIDO]: ', @MotivoCorreccion)
                        ELSE NULL
                    END;
                    UPDATE InventarioSedes
                    SET StockFisicoUnidades = @StockNuevo,
                        CantidadDaniadaAcumulada = @NuevaDanadaAcumulada,
                        UltimaCantidadDaniada = @NuevaCantidadDanada,
                        ObservacionRecepcion = ISNULL(@NuevaObs, ObservacionRecepcion),
                        Estado = @NuevoEstado
                    WHERE Id = @InventarioSedeId;
                    IF @DiferenciaStock <> 0
                    BEGIN
                        DECLARE @RefAjuste NVARCHAR(250) = CONCAT('Corrección merma recepción: ', ISNULL(@MotivoCorreccion, 'Sin detalle'));
                        INSERT INTO TransaccionesKardex (
                            Id, SedeId, EsAlmacenCentral, LoteId, TipoMovimiento,
                            CantidadUnidades, StockAnteriorUnidades, StockNuevoUnidades,
                            PrecioCostoUnitario, Fecha, UsuarioId, ReferenciaDocumento
                        )
                        VALUES (
                            NEWID(), @SedeRegistroId, 0, @LoteId, @TipoMovimientoAjuste,
                            ABS(@DiferenciaStock), @StockAnterior, @StockNuevo,
                            @PrecioCostoUnitario, @FechaActual, @UsuarioId, @RefAjuste
                        );
                    END
                    COMMIT TRANSACTION;
                END;
GO

