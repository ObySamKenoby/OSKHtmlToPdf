<?xml version="1.0" encoding="utf-8"?>
<!-- Templates of the entries imported by toc-custom.xsl, resolved against the folder of the importing style sheet -->
<xsl:stylesheet version="1.0" xmlns:xsl="http://www.w3.org/1999/XSL/Transform" xmlns:o="http://wkhtmltopdf.org/outline"
    exclude-result-prefixes="o">
  <xsl:template match="o:item">
    <div class="entry" id="{@backLink}"><a href="{@link}">Imported <xsl:value-of select="@title"/> page <xsl:value-of select="@page"/></a></div>
    <xsl:apply-templates select="o:item"/>
  </xsl:template>
</xsl:stylesheet>
